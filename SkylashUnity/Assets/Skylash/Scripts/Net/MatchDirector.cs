using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Server-only match rules: free-for-all, first to KillTarget wins, then scores reset.
    /// Not a network object itself; it broadcasts through PlayerNet RPCs.
    /// </summary>
    public class MatchDirector : MonoBehaviour
    {
        public static MatchDirector Instance;
        public const int KillTarget = 15;
        public const int MaxBots = 7;

        byte m_NextColor;
        bool m_Ending;
        float m_ResetAt;
        int m_BotCounter;
        readonly List<NetworkObject> m_Bots = new List<NetworkObject>();

        public int BotCount
        {
            get
            {
                m_Bots.RemoveAll(b => b == null || !b.IsSpawned);
                return m_Bots.Count;
            }
        }

        void Awake() => Instance = this;

        /// <summary>Server: get or create the director (the host's own player can spawn before OnServerStarted fires).</summary>
        public static MatchDirector Ensure()
        {
            if (Instance != null) return Instance;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return null;
            var md = nm.GetComponent<MatchDirector>();
            if (md == null) md = nm.gameObject.AddComponent<MatchDirector>();
            Instance = md;
            return md;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public byte NextColor() => m_NextColor++;

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;

            if (m_Ending && Time.time >= m_ResetAt)
            {
                m_Ending = false;
                foreach (var p in PlayerNet.All)
                {
                    if (p == null || !p.IsSpawned) continue;
                    p.ServerResetScore();
                    p.ServerRespawn();
                }
                Broadcast(PlayerNet.MatchStart, "");
            }
        }

        public void OnKill(PlayerNet killer)
        {
            if (m_Ending || killer == null) return;
            if (killer.Kills.Value >= KillTarget)
            {
                m_Ending = true;
                m_ResetAt = Time.time + 8f;
                Broadcast(PlayerNet.MatchEnd, killer.DisplayName);
            }
        }

        void Broadcast(byte ev, string name)
        {
            foreach (var p in PlayerNet.All)
            {
                if (p == null || !p.IsSpawned) continue;
                p.MatchEventRpc(ev, new FixedString32Bytes(name), KillTarget);
                return; // any spawned player can carry the broadcast
            }
        }

        // ------------------------------------------------------------------ spawning

        /// <summary>Spawn point far from living players (server).</summary>
        public Vector3 PickSpawn(PlayerNet who)
        {
            var points = ArenaBuilder.SpawnPoints;
            if (points.Count == 0) return Vector3.up * 2f;
            Vector3 best = points[0];
            float bestScore = float.MinValue;
            for (int i = 0; i < points.Count; i++)
            {
                float minDist = 999f;
                foreach (var p in PlayerNet.All)
                {
                    if (p == null || p == who || !p.IsAlive) continue;
                    minDist = Mathf.Min(minDist, Vector3.Distance(p.transform.position, points[i]));
                }
                float score = minDist + Random.Range(0f, 25f);
                if (score > bestScore) { bestScore = score; best = points[i]; }
            }
            return best;
        }

        /// <summary>Used by the owner for the very first placement.</summary>
        public static Vector3 PickSpawnLocal(PlayerNet who)
        {
            if (Instance != null) return Instance.PickSpawn(who);
            var points = ArenaBuilder.SpawnPoints;
            if (points.Count == 0) return Vector3.up * 2f;
            return points[Random.Range(0, points.Count)];
        }

        // ------------------------------------------------------------------ bots

        public bool AddBot()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || BotCount >= MaxBots) return false;
            GameObject prefab = nm.NetworkConfig.PlayerPrefab;
            if (prefab == null) return false;
            var go = Instantiate(prefab, PickSpawn(null), Quaternion.identity);
            var net = go.GetComponent<PlayerNet>();
            net.PendingBotNumber = ++m_BotCounter;
            var no = go.GetComponent<NetworkObject>();
            no.Spawn(true);
            m_Bots.Add(no);
            return true;
        }

        public void RemoveBots()
        {
            foreach (var b in m_Bots)
                if (b != null && b.IsSpawned) b.Despawn(true);
            m_Bots.Clear();
        }
    }
}
