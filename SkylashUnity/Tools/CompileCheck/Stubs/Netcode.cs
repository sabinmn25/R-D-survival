// Minimal stand-ins for the package APIs used by the game, written from the documented surface.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Unity.Collections
{
    public struct FixedString32Bytes : IEquatable<FixedString32Bytes>
    {
        string m_S;
        public FixedString32Bytes(string s) { m_S = s; }
        public int Length => m_S == null ? 0 : m_S.Length;
        public override string ToString() => m_S ?? "";
        public bool Equals(FixedString32Bytes o) => o.m_S == m_S;
    }
}

namespace Unity.Netcode
{
    public enum NetworkVariableReadPermission { Everyone, Owner }
    public enum NetworkVariableWritePermission { Server, Owner }
    public enum SendTo { Owner, NotOwner, Server, NotServer, Me, NotMe, Everyone, ClientsAndHost, Authority, NotAuthority, SpecifiedInParams }
    public enum RpcDelivery { Reliable, Unreliable }

    [AttributeUsage(AttributeTargets.Method)]
    public class RpcAttribute : Attribute
    {
        public RpcDelivery Delivery;
        public bool RequireOwnership;
        public RpcAttribute(SendTo target) { }
    }

    public struct RpcReceiveParams { public ulong SenderClientId; }
    public struct RpcParams { public RpcReceiveParams Receive; }

    public class NetworkVariable<T>
    {
        public delegate void OnValueChangedDelegate(T previousValue, T newValue);
        public OnValueChangedDelegate OnValueChanged;
        public NetworkVariable(T value = default, NetworkVariableReadPermission readPerm = NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission writePerm = NetworkVariableWritePermission.Server) { Value = value; }
        public T Value { get; set; }
    }

    public class NetworkObject : MonoBehaviour
    {
        public ulong NetworkObjectId => 0;
        public ulong OwnerClientId => 0;
        public bool IsSpawned => false;
        public bool IsLocalPlayer => false;
        public void Spawn(bool destroyWithScene = false) { }
        public void Despawn(bool destroy = true) { }
    }

    public abstract class NetworkBehaviour : MonoBehaviour
    {
        public NetworkManager NetworkManager => null;
        public NetworkObject NetworkObject => null;
        public bool IsOwner => false;
        public bool IsServer => false;
        public bool IsClient => false;
        public bool IsHost => false;
        public bool IsLocalPlayer => false;
        public bool IsSpawned => false;
        public ulong OwnerClientId => 0;
        public ulong NetworkObjectId => 0;
        public virtual void OnNetworkSpawn() { }
        public virtual void OnNetworkDespawn() { }
    }

    public abstract class NetworkTransport : MonoBehaviour
    {
        public abstract ulong GetCurrentRtt(ulong clientId);
    }

    public class NetworkPrefabs { }

    public class NetworkConfig
    {
        public NetworkTransport NetworkTransport;
        public GameObject PlayerPrefab;
        public uint TickRate = 30;
        public bool EnableSceneManagement = true;
        public bool ConnectionApproval;
        public NetworkPrefabs Prefabs = new NetworkPrefabs();
    }

    public class NetworkManager : MonoBehaviour
    {
        public const ulong ServerClientId = 0;
        public static NetworkManager Singleton => null;
        public NetworkConfig NetworkConfig;
        public bool IsServer => false;
        public bool IsClient => false;
        public bool IsHost => false;
        public bool IsListening => false;
        public bool IsConnectedClient => false;
        public ulong LocalClientId => 0;
        public string DisconnectReason => "";
        public event Action OnServerStarted;
        public event Action<ulong> OnClientConnectedCallback;
        public event Action<ulong> OnClientDisconnectCallback;
        public event Action<bool> OnClientStopped;
        public event Action OnTransportFailure;
        public bool StartHost() => false;
        public bool StartClient() => false;
        public bool StartServer() => false;
        public void Shutdown(bool discardMessageQueue = false) { }
        void Touch() { OnServerStarted?.Invoke(); OnClientConnectedCallback?.Invoke(0); OnClientDisconnectCallback?.Invoke(0); OnClientStopped?.Invoke(false); OnTransportFailure?.Invoke(); }
    }
}

namespace Unity.Netcode.Components
{
    public class NetworkTransform : NetworkBehaviour
    {
        public bool SyncPositionX = true, SyncPositionY = true, SyncPositionZ = true;
        public bool SyncRotAngleX = true, SyncRotAngleY = true, SyncRotAngleZ = true;
        public bool SyncScaleX = true, SyncScaleY = true, SyncScaleZ = true;
        public bool Interpolate = true;
        protected virtual bool OnIsServerAuthoritative() => true;
        public void Teleport(Vector3 newPosition, Quaternion newRotation, Vector3 newScale) { }
    }
}

namespace Unity.Netcode.Transports.UTP
{
    public class UnityTransport : NetworkTransport
    {
        public override ulong GetCurrentRtt(ulong clientId) => 0;
        public void SetConnectionData(string ipv4Address, ushort port, string listenAddress = null) { }
    }
}

namespace Unity.Services.Core
{
    public enum ServicesInitializationState { Uninitialized, Initializing, Initialized }
    public class InitializationOptions { }
    public static class UnityServices
    {
        public static ServicesInitializationState State => ServicesInitializationState.Uninitialized;
        public static Task InitializeAsync(InitializationOptions options = null) => Task.CompletedTask;
    }
}

namespace Unity.Services.Authentication
{
    using Unity.Services.Core;
    public interface IAuthenticationService
    {
        bool IsSignedIn { get; }
        Task SignInAnonymouslyAsync();
    }
    public static class AuthenticationService { public static IAuthenticationService Instance => null; }
    public static class AuthenticationExtensions
    {
        public static InitializationOptions SetProfile(this InitializationOptions o, string profile) => o;
    }
}

namespace Unity.Services.Multiplayer
{
    public interface ISession
    {
        string Code { get; }
        Task LeaveAsync();
    }
    public interface IHostSession : ISession { }
    public class SessionOptions
    {
        public int MaxPlayers;
        public bool IsPrivate;
        public string Name;
    }
    public static class SessionOptionsExtensions
    {
        public static T WithRelayNetwork<T>(this T options, string region = null) where T : SessionOptions => options;
    }
    public interface IMultiplayerService
    {
        Task<IHostSession> CreateSessionAsync(SessionOptions sessionOptions);
        Task<ISession> JoinSessionByCodeAsync(string sessionCode, object joinOptions = null);
    }
    public static class MultiplayerService { public static IMultiplayerService Instance => null; }
}
