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
    ///  - The server validates (alive, range, dodge, rate) and owns health, deaths and scores.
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
        public readonly NetworkVariable<byte> Kit =
            new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> Flags =
            new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> RopeMask =
            new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Vector3> RopeA =
            new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<Vector3> RopeB =
            new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        // ---- server-written state
        public readonly NetworkVariable<float> Health =
            new NetworkVariable<float>(Kits.MaxHealth, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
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

        public KitId KitValue => (KitId)Kit.Value;
        public string DisplayName => PlayerName.Value.Length > 0 ? PlayerName.Value.ToString() : "???";
        public Color PlayerColor => Kits.PlayerColor(ColorIndex.Value);
        public bool IsAlive => IsSpawned && !Dead.Value;
        public bool IsBot => IsBotVar.Value || PendingBotNumber > 0;
        /// <summary>True on the machine that simulates this character (its owner): the local human or the host for bots.</summary>
        public bool Simulates => IsSpawned && IsOwner;
        public bool IsLocalHuman => IsSpawned && IsLocalPlayer;
        public Vector3 Center => transform.position + Vector3.up * 1.0f;
        public bool HasFlag(byte f) => (Flags.Value & f) != 0;

        /// <summary>Kit to use at the next respawn (local human only).</summary>
        [System.NonSerialized] public KitId PendingKit;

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

            Kit.OnValueChanged += OnKitChanged;
            Dead.OnValueChanged += OnDeadChanged;
            Health.OnValueChanged += OnHealthChanged;

            if (IsServer)
            {
                var director = MatchDirector.Ensure();
                if (director != null) ColorIndex.Value = director.NextColor();
                Health.Value = Kits.MaxHealth;
                m_SpawnProtectUntil = Time.time + 2f;
                if (PendingBotNumber > 0)
                {
                    IsBotVar.Value = true;
                    PlayerName.Value = new FixedString32Bytes("BOT-" + PendingBotNumber);
                    Kit.Value = (byte)Random.Range(0, Kits.Count);
                }
            }

            if (IsOwner)
            {
                if (IsLocalPlayer)
                {
                    Local = this;
                    PlayerName.Value = new FixedString32Bytes(GameSettings.SafeName);
                    Kit.Value = (byte)GameSettings.Kit;
                    PendingKit = GameSettings.Kit;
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
            Kit.OnValueChanged -= OnKitChanged;
            Dead.OnValueChanged -= OnDeadChanged;
            Health.OnValueChanged -= OnHealthChanged;
        }

        void OnKitChanged(byte prev, byte now) => Visual.Rebuild();

        void OnHealthChanged(float prev, float now)
        {
            Visual.OnHealthChanged(prev, now);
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
            Health.Value = Kits.MaxHealth;
            Dead.Value = false;
            m_SpawnProtectUntil = Time.time + 1.5f;
            m_LastAttackerId = ulong.MaxValue;
            float yaw = Quaternion.LookRotation(Util.Flat(ArenaBuilder.Center - p).normalized + Vector3.forward * 0.001f).eulerAngles.y;
            RespawnRpc(p, yaw);
        }

        public void ServerApplyHit(PlayerNet attacker, float damage, Vector3 knockback, Vector3 point, HitKind kind, byte fx)
        {
            if (!IsServer || Dead.Value) return;
            if (Time.time < m_SpawnProtectUntil && kind != HitKind.Fall) return;

            damage *= Kits.DamageTaken(KitValue);
            if (attacker != null && attacker != this)
            {
                m_LastAttackerId = attacker.NetworkObjectId;
                m_LastAttackTime = Time.time;
            }

            float hp = Health.Value - damage;
            bool lethal = hp <= 0.01f;
            Health.Value = Mathf.Max(0f, hp);

            HitConfirmedRpc(attacker != null ? attacker.NetworkObjectId : ulong.MaxValue, damage, knockback, point, (byte)kind, fx, lethal);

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
            switch (kind)
            {
                // generous: the server sees both players ~100 ms in the past and they can move at 50 m/s
                case HitKind.WebShot:
                case HitKind.Harpoon: return 110f;
                case HitKind.Slam: return 24f;
                case HitKind.Charge: return 22f;
                case HitKind.Spin: return 26f;
                default: return 20f;
            }
        }

        // ------------------------------------------------------------------ RPCs

        /// <summary>Attacker (owner) -> server: "I hit this target".</summary>
        [Rpc(SendTo.Server)]
        public void SubmitHitRpc(ulong targetId, float damage, Vector3 knockback, Vector3 point, byte kind, byte fx, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
            if (Dead.Value) return;
            PlayerNet target = Find(targetId);
            if (target == null || target == this || target.Dead.Value) return;

            // basic sanity checks (generous: positions are interpolated on the server)
            if (Vector3.Distance(target.transform.position, transform.position) > MaxRange((HitKind)kind)) return;
            if (target.HasFlag(MoveFlags.Dodging) && (HitKind)kind != HitKind.Splat) return;
            if (m_HitBudget < 1f) return;
            m_HitBudget -= 1f;

            damage = Mathf.Clamp(damage, 0f, 60f);
            if (knockback.sqrMagnitude > 45f * 45f) knockback = knockback.normalized * 45f;
            target.ServerApplyHit(this, damage, knockback, point, (HitKind)kind, fx);
        }

        /// <summary>Victim owner -> server: hit a wall hard while launched.</summary>
        [Rpc(SendTo.Server)]
        public void SplatRpc(float impactSpeed, Vector3 point, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || Dead.Value) return;
            PlayerNet attacker = Time.time - m_LastAttackTime < 2f ? Find(m_LastAttackerId) : null;
            float dmg = Mathf.Clamp((impactSpeed - 16f) * 0.6f, 4f, 14f);
            ServerApplyHit(attacker, dmg, Vector3.zero, point, HitKind.Splat, HitFx.None);
        }

        [Rpc(SendTo.Server)]
        public void ReportFallRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId || Dead.Value) return;
            m_SpawnProtectUntil = 0f;
            ServerApplyHit(null, 9999f, Vector3.zero, transform.position, HitKind.Fall, HitFx.None);
        }

        /// <summary>Server -> everyone: a hit landed on this player.</summary>
        [Rpc(SendTo.Everyone)]
        public void HitConfirmedRpc(ulong attackerId, float damage, Vector3 knockback, Vector3 point, byte kind, byte fx, bool lethal)
        {
            LastHitTime = Time.time;
            PlayerNet attacker = attackerId == ulong.MaxValue ? null : Find(attackerId);

            if (Simulates)
            {
                Motor.ApplyKnockback(knockback, fx, (HitKind)kind);
                if (IsLocalPlayer)
                {
                    float power = Mathf.Clamp01(damage / 25f);
                    if (CameraRig.Instance != null) CameraRig.Instance.AddShake(0.35f + power * 0.6f, knockback);
                    HUD.OnLocalHurt(damage, attacker != null ? attacker.transform.position : point);
                    Sfx.Play2D(SfxId.Hurt, 0.7f + power * 0.3f);
                    if ((fx & HitFx.Heavy) != 0) HitStop.Trigger(0.08f);
                }
            }

            Visual.OnHit(knockback, (fx & HitFx.Heavy) != 0);

            // The attacker already played its own predicted feedback; everyone else plays it now.
            bool attackerPredicted = attacker != null && attacker.Simulates;
            if (!attackerPredicted && (HitKind)kind != HitKind.Fall)
            {
                bool heavy = (fx & HitFx.Heavy) != 0 || damage >= 18f;
                FX.Hit(point, knockback, PlayerColor, heavy ? 1.6f : 0.9f);
                Sfx.Play(heavy ? SfxId.HitHeavy : SfxId.HitLight, point, 0.9f);
                FX.AddNumber(point + Vector3.up * 0.5f, damage, heavy, IsLocalPlayer ? new Color(1f, 0.35f, 0.3f) : Color.white);
            }

            if (lethal && attacker != null && attacker.IsLocalHuman)
                HUD.OnLocalKill(DisplayName);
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
            Sfx.Play(kind == FX.ProjWeb ? SfxId.WebFire : SfxId.HookFire, origin, 0.8f);
        }

        public const byte EvSlam = 1, EvDash = 2, EvJump = 3, EvLand = 4, EvHook = 5, EvCharge = 6, EvSpin = 7;

        /// <summary>Owner -> others: one-shot movement effects (slam shockwave, dash, etc).</summary>
        [Rpc(SendTo.NotMe)]
        public void EventFxRpc(byte ev, Vector3 pos, float power)
        {
            PlayEvent(ev, pos, power, false);
        }

        public void PlayEvent(byte ev, Vector3 pos, float power, bool local)
        {
            switch (ev)
            {
                case EvSlam:
                    FX.GroundRing(pos, 6f + power * 0.25f, new Color(1f, 0.75f, 0.4f, 0.9f));
                    FX.GroundRing(pos, 3f + power * 0.12f, new Color(1f, 1f, 1f, 0.9f));
                    FX.Dust(pos, 26, 14f, 2.2f);
                    FX.Burst(pos + Vector3.up * 0.5f, new Color(1f, 0.6f, 0.2f), 20, 18f);
                    Sfx.Play(SfxId.Slam, pos, 1f);
                    if (CameraRig.Instance != null)
                    {
                        float d = CameraRig.Instance.DistanceTo(pos);
                        CameraRig.Instance.AddShake(Mathf.Clamp01(1.2f - d / 30f), Vector3.down);
                    }
                    break;
                case EvDash:
                    Sfx.Play(SfxId.Dash, pos, 0.8f);
                    FX.Ring(pos, 2.5f, new Color(1f, 1f, 1f, 0.6f));
                    break;
                case EvJump:
                    Sfx.Play(SfxId.Jump, pos, 0.6f);
                    FX.Dust(pos, 5, 3f, 0.8f);
                    break;
                case EvLand:
                    Sfx.Play(SfxId.Land, pos, Mathf.Clamp01(power / 25f) + 0.2f);
                    FX.Dust(pos, Mathf.RoundToInt(4 + power * 0.4f), 2f + power * 0.15f, 1f);
                    break;
                case EvHook:
                    Sfx.Play(SfxId.HookHit, pos, 0.7f);
                    FX.Hit(pos, Vector3.up, Color.gray, 0.35f);
                    break;
                case EvCharge:
                    Sfx.Play(SfxId.Dash, pos, 1f, 0.7f);
                    FX.Ring(pos, 4f, new Color(1f, 0.6f, 0.2f, 0.8f));
                    break;
                case EvSpin:
                    Sfx.Play(SfxId.Spin, pos, 0.9f);
                    break;
            }
        }

        /// <summary>Server -> owner: respawn at a position.</summary>
        [Rpc(SendTo.Owner)]
        public void RespawnRpc(Vector3 pos, float yaw)
        {
            if (IsLocalPlayer)
            {
                GameSettings.Kit = PendingKit;
                Kit.Value = (byte)PendingKit;
            }
            else if (Brain != null && Random.value < 0.35f)
            {
                Kit.Value = (byte)Random.Range(0, Kits.Count);
            }
            Motor.Teleport(pos, yaw);
            Motor.OnRespawned();
        }

        [Rpc(SendTo.Everyone)]
        public void KillFeedRpc(FixedString32Bytes killer, FixedString32Bytes victim, byte kind, ulong killerId, byte killerColor, byte victimColor)
        {
            HUD.AddKill(killer.ToString(), victim.ToString(), (HitKind)kind, Kits.PlayerColor(killerColor), Kits.PlayerColor(victimColor));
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
        public void ReportHit(PlayerNet target, float damage, Vector3 knockback, Vector3 point, HitKind kind, byte fx, float hitStop, float shake)
        {
            if (target == null || !target.IsAlive || target == this) return;
            if (target.HasFlag(MoveFlags.Dodging) && kind != HitKind.Splat)
            {
                // dodged: small whiff feedback only
                FX.Ring(point, 1.5f, new Color(0.6f, 0.9f, 1f, 0.6f));
                return;
            }
            if (IsServer && Time.time < target.SpawnProtectUntil) return; // (only the host knows spawn protection timing)

            bool heavy = (fx & HitFx.Heavy) != 0 || damage >= 18f;
            FX.Hit(point, knockback, target.PlayerColor, heavy ? 1.8f : 1f);
            Sfx.Play(heavy ? SfxId.HitHeavy : SfxId.HitLight, point, 1f, heavy ? 0.9f : 1.05f);
            FX.AddNumber(point + Vector3.up * 0.5f, damage * Kits.DamageTaken(target.KitValue), heavy || damage >= 25f, damage >= 25f ? new Color(1f, 0.8f, 0.2f) : Color.white);
            target.Visual.OnHit(knockback, heavy);

            if (IsLocalPlayer)
            {
                HitStop.Trigger(hitStop);
                if (CameraRig.Instance != null) CameraRig.Instance.AddShake(shake, knockback);
                HUD.OnLocalHitConfirm(damage, heavy);
            }

            SubmitHitRpc(target.NetworkObjectId, damage, knockback, point, (byte)kind, fx);
        }
    }
}
