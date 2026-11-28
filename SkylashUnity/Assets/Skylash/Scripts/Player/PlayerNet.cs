using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// The one NetworkBehaviour on the player prefab. Owns replicated state, RPCs and server-side rules.
    ///
    /// Authority model (tuned for responsive PvP between friends):
    ///  - Movement is owner-authoritative (OwnerNetworkTransform), so grappling never waits for the network.
    ///  - The attacker detects hits locally and shows feedback instantly, then asks the server to apply them.
    ///  - The server validates (alive, range, dodge, parry, rate) and owns health, deaths and scores.
    ///  - Knockback is applied by whoever owns the victim, on the server's confirmation.
    /// Bots are the same prefab, spawned and owned by the server.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class PlayerNet : NetworkBehaviour
    {
        public static readonly List<PlayerNet> All = new List<PlayerNet>();
        public static PlayerNet Local;

        // ---- owner-written state
        public readonly NetworkVariable<FixedString32Bytes> PlayerName =
            new NetworkVariable<FixedString32Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<uint> LoadoutBits =
            new NetworkVariable<uint>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> WeaponVar =
            new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<ushort> Flags =
            new NetworkVariable<ushort>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> RopeMask =
            new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Vector3> RopeA =
            new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Vector3> RopeB =
            new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        // ---- server-written state
        public readonly NetworkVariable<float> Health =
            new NetworkVariable<float>(Arsenal.MaxHealth, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<bool> Dead =
            new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<int> Kills =
            new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<int> Deaths =
            new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<byte> ColorIndex =
            new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<bool> IsBotVar =
            new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public PlayerMotor Motor { get; private set; }
        public PlayerCombat Combat { get; private set; }
        public PlayerVisual Visual { get; private set; }
        public OwnerNetworkTransform NetTransform { get; private set; }
        public CharacterController Controller { get; private set; }
        public BotBrain Brain { get; private set; }

        /// <summary>Set by the server before spawning a bot.</summary>
        [System.NonSerialized] public int PendingBotNumber;

        public Loadout Gear => Loadout.Unpack(LoadoutBits.Value);
        public GearId GearValue => Gear.Gear;
        public WeaponId WeaponValue => (WeaponId)Mathf.Min(WeaponVar.Value, Arsenal.WeaponCount - 1);
        public string DisplayName => PlayerName.Value.Length > 0 ? PlayerName.Value.ToString() : "???";
        public Color PlayerColor => Arsenal.PlayerColor(ColorIndex.Value);
        public bool IsAlive => IsSpawned && !Dead.Value;
        public bool IsBot => IsBotVar.Value || PendingBotNumber > 0;
        /// <summary>True on the machine that simulates this character (its owner): the local human or the host for bots.</summary>
        public bool Simulates => IsSpawned && IsOwner;
        public bool IsLocalHuman => IsSpawned && IsLocalPlayer;
        public Vector3 Center => transform.position + Vector3.up * 1.0f;
        public bool HasFlag(ushort f) => (Flags.Value & f) != 0;

        /// <summary>Loadout to use at the next respawn (local human only).</summary>
        [System.NonSerialized] public Loadout PendingLoadout;

        float m_RespawnAt = -1f;
        float m_SpawnProtectUntil;
        ulong m_LastAttackerId = ulong.MaxValue;
        float m_LastAttackTime = -99f;
        float m_HitBudget;
        bool m_NeedsInitialPlacement;
        float m_LastFallReport = -99f;

        public float SpawnProtectUntil => m_SpawnProtectUntil;
        public float LastHitTime { get; private set; } = -99f;

        void Awake()
        {
            Controller = GetComponent<CharacterController>();
            NetTransform = GetComponent<OwnerNetworkTransform>();
            // (no '??' here: Unity's fake-null objects in the editor break the null-coalescing operator)
            Motor = GetComponent<PlayerMotor>();
            if (Motor == null) Motor = gameObject.AddComponent<PlayerMotor>();
            Combat = GetComponent<PlayerCombat>();
            if (Combat == null) Combat = gameObject.AddComponent<PlayerCombat>();
            Visual = GetComponent<PlayerVisual>();
            if (Visual == null) Visual = gameObject.AddComponent<PlayerVisual>();
            gameObject.layer = Layers.Player;
            Layers.Configure();
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            Motor.Bind(this);
            Combat.Bind(this);
            Visual.Bind(this);

            LoadoutBits.OnValueChanged += OnLoadoutChanged;
            WeaponVar.OnValueChanged += OnWeaponChanged;
            Dead.OnValueChanged += OnDeadChanged;

            if (IsServer)
            {
                var director = MatchDirector.Ensure();
                if (director != null) ColorIndex.Value = director.NextColor();
                Health.Value = Arsenal.MaxHealth;
                m_SpawnProtectUntil = Time.time + 2f;
                if (PendingBotNumber > 0)
                {
                    IsBotVar.Value = true;
                    PlayerName.Value = new FixedString32Bytes("BOT-" + PendingBotNumber);
                    var botLoadout = Loadout.Random();
                    LoadoutBits.Value = botLoadout.Pack();
                    var carried = botLoadout.Carried();
                    WeaponVar.Value = (byte)carried[Random.Range(0, carried.Length)];
                }
            }

            if (IsOwner)
            {
                if (IsLocalPlayer)
                {
                    Local = this;
                    PlayerName.Value = new FixedString32Bytes(GameSettings.SafeName);
                    LoadoutBits.Value = GameSettings.Loadout.Pack();
                    PendingLoadout = GameSettings.Loadout;
                    WeaponVar.Value = (byte)GameSettings.Loadout.First;
                    if (CameraRig.Instance != null) CameraRig.Instance.SetTarget(this);
                    HUD.OnLocalSpawned();
                }
                else
                {
                    Brain = gameObject.AddComponent<BotBrain>();
                    Brain.Bind(this);
                }
                m_NeedsInitialPlacement = true;
            }

            Visual.Rebuild();
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (Local == this) Local = null;
            LoadoutBits.OnValueChanged -= OnLoadoutChanged;
            WeaponVar.OnValueChanged -= OnWeaponChanged;
            Dead.OnValueChanged -= OnDeadChanged;
        }

        void OnWeaponChanged(byte prev, byte now) => Visual.OnWeaponChanged();

        void OnLoadoutChanged(uint prev, uint now)
        {
            Visual.Rebuild();
            if (Simulates) Combat.OnLoadoutChanged();
        }

        void OnDeadChanged(bool prev, bool now)
        {
            if (now)
            {
                Visual.OnDied();
                if (Simulates)
                {
                    Motor.OnDied();
                    Combat.CancelAll();
                }
            }
            else
            {
                Visual.OnRespawned();
            }
        }

        // ------------------------------------------------------------------ per-frame driver

        void Update()
        {
            if (!IsSpawned) return;

            if (IsServer) ServerUpdate();

            if (!Simulates) return;

            if (m_NeedsInitialPlacement)
            {
                m_NeedsInitialPlacement = false;
                Vector3 p = MatchDirector.PickSpawnLocal(this);
                Motor.Teleport(p, Random.Range(0f, 360f));
            }

            InputFrame input = default;
            if (IsLocalPlayer) input = LocalInput.Read();
            else if (Brain != null) input = Brain.Think();

            float dt = Time.deltaTime;
            if (IsLocalPlayer) dt *= HitStop.Scale;

            Motor.Tick(input, dt);
            Combat.Tick(input, dt);
            Motor.PublishState();

            if (!Dead.Value && ArenaBuilder.IsOutOfBounds(transform.position) && Time.time - m_LastFallReport > 1f)
            {
                m_LastFallReport = Time.time;
                ReportFallRpc();
            }
        }

        void ServerUpdate()
        {
            m_HitBudget = Mathf.Min(m_HitBudget + Time.deltaTime * 14f, 14f);

            if (Dead.Value && m_RespawnAt > 0f && Time.time >= m_RespawnAt)
            {
                m_RespawnAt = -1f;
                ServerRespawn();
            }
        }

        // ------------------------------------------------------------------ server rules

        public void ServerRespawn()
        {
            if (!IsServer) return;
            Vector3 p = MatchDirector.Instance != null ? MatchDirector.Instance.PickSpawn(this) : MatchDirector.PickSpawnLocal(this);
            Health.Value = Arsenal.MaxHealth;
            Dead.Value = false;
            m_SpawnProtectUntil = Time.time + 1.5f;
            m_LastAttackerId = ulong.MaxValue;
            float yaw = Quaternion.LookRotation(Util.Flat(ArenaBuilder.Center - p).normalized + Vector3.forward * 0.001f).eulerAngles.y;
            RespawnRpc(p, yaw);
        }

        public void ServerApplyHit(PlayerNet attacker, float damage, Vector3 knockback, Vector3 point, HitKind kind, byte fx, byte tags)
        {
            if (!IsServer || Dead.Value) return;
            if (Time.time < m_SpawnProtectUntil && kind != HitKind.Fall) return;

            if (attacker != null && attacker != this)
            {
                m_LastAttackerId = attacker.NetworkObjectId;
                m_LastAttackTime = Time.time;
            }

            float hp = Health.Value - damage;
            bool lethal = hp <= 0.01f;
            Health.Value = Mathf.Max(0f, hp);

            HitConfirmedRpc(attacker != null ? attacker.NetworkObjectId : ulong.MaxValue, damage, knockback, point, (byte)kind, fx, tags, lethal);

            if (lethal) ServerKill(attacker, kind);
        }

        void ServerKill(PlayerNet attacker, HitKind kind)
        {
            Dead.Value = true;
            Deaths.Value++;
            m_RespawnAt = Time.time + 3.2f;

            PlayerNet killer = attacker;
            if ((killer == null || killer == this) && m_LastAttackerId != ulong.MaxValue && Time.time - m_LastAttackTime < 6f)
                killer = Find(m_LastAttackerId);

            if (killer != null && killer != this)
            {
                killer.Kills.Value++;
                KillFeedRpc(new FixedString32Bytes(killer.DisplayName), new FixedString32Bytes(DisplayName), (byte)kind, killer.NetworkObjectId, killer.ColorIndex.Value, ColorIndex.Value);
                if (MatchDirector.Instance != null) MatchDirector.Instance.OnKill(killer);
            }
            else
            {
                KillFeedRpc(default, new FixedString32Bytes(DisplayName), (byte)kind, ulong.MaxValue, 0, ColorIndex.Value);
            }
        }

        public void ServerResetScore()
        {
            if (!IsServer) return;
            Kills.Value = 0;
            Deaths.Value = 0;
        }

        public static PlayerNet Find(ulong networkObjectId)
        {
            for (int i = 0; i < All.Count; i++)
                if (All[i] != null && All[i].IsSpawned && All[i].NetworkObjectId == networkObjectId) return All[i];
            return null;
        }

        static float MaxRange(HitKind kind)
        {
            // generous: the server sees both players ~100 ms in the past and they can move at 50+ m/s
            switch (kind)
            {
                case HitKind.Bullet:
                case HitKind.Rail:
                case HitKind.Explosion: return 340f;
                case HitKind.Wave: return 75f;
                case HitKind.Blast: return 40f;
                case HitKind.Hook:
                case HitKind.Snare: return 110f;
                case HitKind.Meteor:
                case HitKind.Pulse: return 26f;
                case HitKind.Joust:
                case HitKind.Spin: return 28f;
                default: return 22f;
            }
        }

        static bool Parryable(HitKind k) => k != HitKind.Fall && k != HitKind.Splat && k != HitKind.Pulse && k != HitKind.Counter;

        // ------------------------------------------------------------------ RPCs

        /// <summary>Attacker (owner) -> server: "I hit this target".</summary>
        [Rpc(SendTo.Server)]
        public void SubmitHitRpc(ulong targetId, float damage, Vector3 knockback, Vector3 point, byte kind, byte fx, byte tags, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
            if (Dead.Value) return;
            PlayerNet target = Find(targetId);
            if (target == null || target == this || target.Dead.Value) return;

            var hk = (HitKind)kind;
            if (Vector3.Distance(target.transform.position, transform.position) > MaxRange(hk)) return;
            if (m_HitBudget < 1f) return;
            m_HitBudget -= 1f;

            // perfect dodge: the attack passes through and the dodger is rewarded
            if (target.HasFlag(MoveFlags.Dodging) && hk != HitKind.Splat)
            {
                target.DodgedRpc(NetworkObjectId);
                return;
            }

            // parry: no damage; the attacker is staggered and knocked away instead
            if (target.HasFlag(MoveFlags.Countering) && Parryable(hk))
            {
                Vector3 away = (transform.position - target.transform.position);
                away = away.sqrMagnitude > 0.01f ? away.normalized : -target.transform.forward;
                ServerApplyHit(target, 6f, away * 16f + Vector3.up * 6f, Center, HitKind.Counter, (byte)(HitFx.Heavy | HitFx.CutRopes), HitTags.Counter);
                target.CounterSucceededRpc(NetworkObjectId);
                return;
            }

            damage = Mathf.Clamp(damage, 0f, 70f);
            if (knockback.sqrMagnitude > 48f * 48f) knockback = knockback.normalized * 48f;
            target.ServerApplyHit(this, damage, knockback, point, hk, fx, tags);
        }

        /// <summary>Victim owner -> server: hit a wall hard while launched.</summary>
        [Rpc(SendTo.Server)]
        public void SplatRpc(float impactSpeed, Vector3 point, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || Dead.Value) return;
            PlayerNet attacker = Time.time - m_LastAttackTime < 2f ? Find(m_LastAttackerId) : null;
            float dmg = Mathf.Clamp((impactSpeed - 15f) * 0.7f, 5f, 18f);
            ServerApplyHit(attacker, dmg, Vector3.zero, point, HitKind.Splat, HitFx.None, 0);
        }

        [Rpc(SendTo.Server)]
        public void ReportFallRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || Dead.Value) return;
            m_SpawnProtectUntil = 0f;
            ServerApplyHit(null, 9999f, Vector3.zero, transform.position, HitKind.Fall, HitFx.None, 0);
        }

        /// <summary>Server -> everyone: a hit landed on this player.</summary>
        [Rpc(SendTo.Everyone)]
        public void HitConfirmedRpc(ulong attackerId, float damage, Vector3 knockback, Vector3 point, byte kind, byte fx, byte tags, bool lethal)
        {
            LastHitTime = Time.time;
            PlayerNet attacker = attackerId == ulong.MaxValue ? null : Find(attackerId);
            bool heavy = (fx & HitFx.Heavy) != 0 || damage >= 18f;

            if (Simulates)
            {
                Motor.ApplyKnockback(knockback, fx, (HitKind)kind);
                Combat.OnGotHit();
                if (IsLocalPlayer)
                {
                    float power = Mathf.Clamp01(damage / 25f);
                    if (CameraRig.Instance != null) CameraRig.Instance.AddShake(0.3f + power * 0.55f, knockback);
                    HUD.OnLocalHurt(damage, attacker != null ? attacker.transform.position : point, (HitKind)kind);
                    Sfx.Play2D(SfxId.Hurt, 0.7f + power * 0.3f);
                    if (heavy) HitStop.Trigger(0.07f);
                }
            }

            Visual.OnHit(knockback, heavy);

            // The attacker already played its own predicted feedback; everyone else plays it now.
            bool attackerPredicted = attacker != null && attacker.Simulates && (HitKind)kind != HitKind.Counter;
            if (!attackerPredicted && (HitKind)kind != HitKind.Fall)
            {
                FX.Hit(point, knockback, PlayerColor, heavy ? 1.6f : 0.9f);
                Sfx.Play(heavy ? SfxId.HitHeavy : SfxId.HitLight, point, 0.9f);
                FX.AddNumber(point + Vector3.up * 0.5f, damage, heavy, IsLocalPlayer ? new Color(1f, 0.35f, 0.3f) : Color.white, IsLocalPlayer ? "" : HitTags.Describe(tags));
            }

            if (lethal && attacker != null && attacker.Simulates) attacker.Motor.KillBonus();
            if (lethal && attacker != null && attacker.IsLocalHuman)
                HUD.OnLocalKill(DisplayName);
        }

        /// <summary>Owner -> others: gunfire visuals (tracers, beams, blasts, waves).</summary>
        [Rpc(SendTo.NotMe)]
        public void ShotFxRpc(byte weapon, Vector3 from, Vector3 to, int seed)
        {
            Visual.PlayShot((WeaponId)weapon);
            FX.Shot((WeaponId)weapon, from, to, seed, PlayerColor);
            Sfx.Play(Sfx.GunSound((WeaponId)weapon), from, 0.9f);
        }

        /// <summary>Owner -> others: a (possibly homing) rocket.</summary>
        [Rpc(SendTo.NotMe)]
        public void RocketFxRpc(Vector3 origin, Vector3 dir, ulong targetId)
        {
            FX.SpawnRocket(origin, dir, Find(targetId));
            Sfx.Play(SfxId.Rocket, origin, 0.9f);
        }

        /// <summary>Owner -> others: a rocket blew up here (visual only).</summary>
        [Rpc(SendTo.NotMe)]
        public void ExplosionFxRpc(Vector3 pos)
        {
            FX.Explosion(pos, 1f);
            Sfx.Play(SfxId.Explosion, pos, 1f);
        }

        /// <summary>Server -> dodger: an attack went through your dodge (perfect dodge).</summary>
        [Rpc(SendTo.Owner)]
        public void DodgedRpc(ulong attackerId)
        {
            Motor.OnPerfectDodge();
            if (IsLocalPlayer) HUD.OnPerfectDodge();
            FX.Ring(Center, 3.5f, new Color(0.7f, 0.95f, 1f, 0.9f));
            Sfx.Play(SfxId.Dash, Center, 0.9f, 1.4f);
        }

        /// <summary>Server -> everyone: this player parried someone.</summary>
        [Rpc(SendTo.Everyone)]
        public void CounterSucceededRpc(ulong attackerId)
        {
            FX.Burst(Center, Color.white, 18, 14f);
            FX.Ring(Center, 4.5f, new Color(1f, 1f, 1f, 1f));
            Sfx.Play(SfxId.Clang, Center, 1f);
            if (Simulates)
            {
                PlayerNet a = Find(attackerId);
                Combat.OnCounterSuccess(a);
                if (IsLocalPlayer)
                {
                    HitStop.Trigger(0.12f);
                    HUD.OnLocalCounter();
                }
            }
        }

        /// <summary>Owner -> others: play an attack animation.</summary>
        [Rpc(SendTo.NotMe)]
        public void AttackFxRpc(byte style, float duration)
        {
            Visual.PlayAttack((AttackStyle)style, duration);
        }

        /// <summary>Owner -> others: spawn a visual-only projectile.</summary>
        [Rpc(SendTo.NotMe)]
        public void ProjectileFxRpc(byte kind, Vector3 origin, Vector3 dir)
        {
            FX.SpawnVisualProjectile(kind, origin, dir);
            Sfx.Play(kind == FX.ProjSnare ? SfxId.WebFire : SfxId.HookFire, origin, 0.8f);
        }

        public const byte EvMeteor = 1, EvDash = 2, EvPulse = 3, EvCounter = 4, EvOverdrive = 5, EvSpin = 6, EvJoust = 7, EvZip = 8;

        /// <summary>Owner -> others: one-shot effects (impacts, skill casts).</summary>
        [Rpc(SendTo.NotMe)]
        public void EventFxRpc(byte ev, Vector3 pos, float power)
        {
            PlayEvent(ev, pos, power, false);
        }

        public void PlayEvent(byte ev, Vector3 pos, float power, bool local)
        {
            switch (ev)
            {
                case EvMeteor:
                    FX.GroundRing(pos, 6f + power * 0.25f, new Color(1f, 0.6f, 0.3f, 0.9f));
                    FX.GroundRing(pos, 3f + power * 0.12f, new Color(1f, 1f, 1f, 0.9f));
                    FX.Dust(pos, 26, 14f, 2.2f);
                    FX.Burst(pos + Vector3.up * 0.5f, new Color(1f, 0.55f, 0.25f), 22, 18f);
                    Sfx.Play(SfxId.Slam, pos, 1f);
                    ShakeNear(pos, 1.2f, 30f, Vector3.down);
                    break;
                case EvPulse:
                    FX.Ring(pos, 9f, new Color(0.65f, 0.6f, 1f, 0.95f));
                    FX.GroundRing(pos, 14f, new Color(0.65f, 0.6f, 1f, 0.8f));
                    FX.Burst(pos, new Color(0.7f, 0.65f, 1f), 26, 20f);
                    Sfx.Play(SfxId.Pulse, pos, 1f);
                    ShakeNear(pos, 0.7f, 20f, Vector3.up);
                    break;
                case EvCounter:
                    FX.Ring(pos, 2.4f, new Color(1f, 1f, 1f, 0.9f));
                    Sfx.Play(SfxId.Charge, pos, 0.6f, 1.6f);
                    break;
                case EvOverdrive:
                    FX.Ring(pos, 5f, new Color(1f, 0.7f, 0.3f, 0.95f));
                    FX.Burst(pos, new Color(1f, 0.7f, 0.3f), 14, 12f);
                    Sfx.Play(SfxId.Charge, pos, 0.9f, 0.8f);
                    break;
                case EvSpin:
                    Sfx.Play(SfxId.Spin, pos, 0.9f);
                    break;
                case EvJoust:
                    Sfx.Play(SfxId.Charge, pos, 0.8f, 1.2f);
                    break;
                case EvZip:
                    Sfx.Play(SfxId.WebFire, pos, 0.9f, 0.8f);
                    break;
            }
        }

        static void ShakeNear(Vector3 pos, float amount, float radius, Vector3 dir)
        {
            if (CameraRig.Instance == null) return;
            float d = CameraRig.Instance.DistanceTo(pos);
            CameraRig.Instance.AddShake(Mathf.Clamp01(amount * (1f - d / radius)), dir);
        }

        /// <summary>Server -> owner: respawn at a position.</summary>
        [Rpc(SendTo.Owner)]
        public void RespawnRpc(Vector3 pos, float yaw)
        {
            if (IsLocalPlayer)
            {
                GameSettings.Loadout = PendingLoadout;
                LoadoutBits.Value = PendingLoadout.Pack();
            }
            else if (Brain != null && Random.value < 0.35f)
            {
                LoadoutBits.Value = Loadout.Random().Pack();
            }
            Motor.Teleport(pos, yaw);
            Motor.OnRespawned();
            Combat.OnRespawned();
        }

        [Rpc(SendTo.Everyone)]
        public void KillFeedRpc(FixedString32Bytes killer, FixedString32Bytes victim, byte kind, ulong killerId, byte killerColor, byte victimColor)
        {
            HUD.AddKill(killer.ToString(), victim.ToString(), (HitKind)kind, Arsenal.PlayerColor(killerColor), Arsenal.PlayerColor(victimColor));
            if (IsLocalPlayer) HUD.OnLocalDied(killer.ToString());
        }

        public const byte MatchStart = 1, MatchEnd = 2;

        [Rpc(SendTo.Everyone)]
        public void MatchEventRpc(byte ev, FixedString32Bytes name, int killTarget)
        {
            HUD.OnMatchEvent(ev, name.ToString(), killTarget);
        }

        // ------------------------------------------------------------------ local helpers

        /// <summary>Called on the attacker's machine: instant feedback + request to the server.</summary>
        public void ReportHit(PlayerNet target, float damage, Vector3 knockback, Vector3 point, HitKind kind, byte fx, byte tags, float hitStop, float shake)
        {
            if (target == null || !target.IsAlive || target == this) return;
            if (target.HasFlag(MoveFlags.Dodging) && kind != HitKind.Splat)
            {
                FX.Ring(point, 1.6f, new Color(0.6f, 0.9f, 1f, 0.6f));
                if (IsLocalPlayer) HUD.OnLocalWhiff("회피됨");
                SubmitHitRpc(target.NetworkObjectId, damage, knockback, point, (byte)kind, fx, tags); // the server rewards the dodger
                return;
            }
            if (target.HasFlag(MoveFlags.Countering) && Parryable(kind))
            {
                SubmitHitRpc(target.NetworkObjectId, damage, knockback, point, (byte)kind, fx, tags); // parried: feedback comes back from the server
                return;
            }
            if (IsServer && Time.time < target.SpawnProtectUntil) return; // (only the host knows spawn protection timing)

            bool heavy = (fx & HitFx.Heavy) != 0 || damage >= 18f;
            bool crit = (tags & (HitTags.Sweet | HitTags.Head | HitTags.Counter)) != 0;
            FX.Hit(point, knockback, target.PlayerColor, heavy ? 1.8f : crit ? 1.4f : 1f);
            Sfx.Play(heavy ? SfxId.HitHeavy : SfxId.HitLight, point, 1f, heavy ? 0.9f : 1.05f);
            if (crit) Sfx.Play(SfxId.Clang, point, 0.6f, 1.3f);
            FX.AddNumber(point + Vector3.up * 0.5f, damage, heavy || crit, crit ? new Color(1f, 0.82f, 0.25f) : Color.white, HitTags.Describe(tags));
            if (kind == HitKind.Melee || kind == HitKind.Spin || kind == HitKind.Takedown)
                FX.SlashArc(point, knockback, crit ? new Color(1f, 0.9f, 0.6f) : Color.white, heavy ? 1.4f : 1f);
            target.Visual.OnHit(knockback, heavy);

            if (IsLocalPlayer)
            {
                HitStop.Trigger(hitStop * (crit ? 1.3f : 1f));
                if (CameraRig.Instance != null) CameraRig.Instance.AddShake(shake * (crit ? 1.2f : 1f), knockback);
                if (CameraRig.Instance != null && (heavy || crit)) CameraRig.Instance.ImpactZoom(crit ? 1f : 0.6f);
                HUD.OnLocalHitConfirm(damage, heavy || crit, tags);
            }

            SubmitHitRpc(target.NetworkObjectId, damage, knockback, point, (byte)kind, fx, tags);
        }
    }
}
