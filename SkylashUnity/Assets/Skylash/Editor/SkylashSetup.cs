using System.IO;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Skylash.EditorTools
{
    /// <summary>
    /// One-time project setup. When the project is opened for the first time (no generated scene yet) this
    /// creates the base materials, the networked player prefab and the game scene, adds the scene to the build,
    /// and sets player settings (windowed, run in background). Re-run any time from the "Skylash" menu.
    /// </summary>
    [InitializeOnLoad]
    public static class SkylashSetup
    {
        const string Root = "Assets/Skylash";
        const string GeneratedDir = Root + "/Generated";
        const string ResourcesDir = Root + "/Resources";
        const string ScenePath = Root + "/Skylash.unity";
        const string PrefabPath = GeneratedDir + "/SkylashPlayer.prefab";

        static SkylashSetup()
        {
            EditorApplication.delayCall += AutoSetup;
        }

        static void AutoSetup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoSetup;
                return;
            }
            bool missing = !File.Exists(ScenePath) || !File.Exists(PrefabPath);
            if (missing)
            {
                Debug.Log("[Skylash] 첫 실행: 게임 씬과 플레이어 프리팹을 생성합니다...");
                Build();
                return;
            }

            // first open of the project: jump straight into the game scene instead of an empty Untitled one
            Scene active = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(active.path) && !active.isDirty && SessionState.GetBool("SkylashOpened", false) == false)
            {
                SessionState.SetBool("SkylashOpened", true);
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
        }

        [MenuItem("Skylash/게임 씬 열기 (Open Game Scene)", priority = 0)]
        static void OpenScene()
        {
            if (!File.Exists(ScenePath)) Build();
            else if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        [MenuItem("Skylash/씬과 프리팹 다시 만들기 (Rebuild Scene && Prefab)", priority = 1)]
        static void RebuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        [MenuItem("Skylash/README 열기", priority = 20)]
        static void OpenReadme()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "README.md"));
            if (File.Exists(path)) EditorUtility.OpenWithDefaultApp(path);
        }

        public static void Build()
        {
            EnsureFolder(Root);
            EnsureFolder(GeneratedDir);
            EnsureFolder(ResourcesDir);

            CreateMaterials();
            GameObject prefab = CreatePlayerPrefab();
            CreateScene(prefab);
            ConfigurePlayerSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Skylash] 설정 완료! 씬: " + ScenePath + " — ▶ 버튼을 눌러 플레이하세요.");
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string name = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        static void CreateMaterials()
        {
            bool urp = GraphicsSettings.currentRenderPipeline != null;
            Shader lit = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
            if (lit == null) lit = Shader.Find("Standard");
            Shader fx = Shader.Find("Sprites/Default");

            SaveMaterial(ResourcesDir + "/SkylashLit.mat", lit);
            SaveMaterial(ResourcesDir + "/SkylashEffect.mat", fx);
            // additive particles for sparks / flashes / trails (built-in pipeline; URP falls back to alpha blending)
            Shader add = urp ? null : Shader.Find("Legacy Shaders/Particles/Additive");
            if (add != null) SaveMaterial(ResourcesDir + "/SkylashAdditive.mat", add);
            Material glow = SaveMaterial(ResourcesDir + "/SkylashGlow.mat", lit);
            if (glow != null)
            {
                // an emissive variant, so the _EMISSION shader keyword survives build-time variant stripping
                glow.EnableKeyword("_EMISSION");
                glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                glow.SetColor("_EmissionColor", Color.white);
                EditorUtility.SetDirty(glow);
            }
        }

        static Material SaveMaterial(string path, Shader shader)
        {
            if (shader == null) return null;
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.shader = shader;
                EditorUtility.SetDirty(existing);
                return existing;
            }
            var mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static GameObject CreatePlayerPrefab()
        {
            var go = new GameObject("SkylashPlayer");
            go.layer = Layers.Player;

            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.4f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.05f;
            cc.minMoveDistance = 0f;

            go.AddComponent<NetworkObject>();
            var nt = go.AddComponent<OwnerNetworkTransform>();
            nt.SyncRotAngleX = false;
            nt.SyncRotAngleZ = false;
            nt.SyncScaleX = false;
            nt.SyncScaleY = false;
            nt.SyncScaleZ = false;
            nt.Interpolate = true;

            go.AddComponent<PlayerNet>();
            go.AddComponent<PlayerMotor>();
            go.AddComponent<PlayerCombat>();
            go.AddComponent<PlayerVisual>();

            PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);

            // Save once more now that the asset (and its GUID) exists, so NetworkObject's GlobalObjectIdHash is generated from it.
            var contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
            PrefabUtility.UnloadPrefabContents(contents);
            AssetDatabase.ImportAsset(PrefabPath, ImportAssetOptions.ForceUpdate);

            return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        }

        static void CreateScene(GameObject playerPrefab)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var nmGo = new GameObject("NetworkManager");
            var nm = nmGo.AddComponent<NetworkManager>();
            var transport = nmGo.AddComponent<UnityTransport>();
            if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
            nm.NetworkConfig.NetworkTransport = transport;
            nm.NetworkConfig.PlayerPrefab = playerPrefab;
            nm.NetworkConfig.TickRate = 60;
            nm.NetworkConfig.EnableSceneManagement = false;
            nm.NetworkConfig.ConnectionApproval = false;
            nmGo.AddComponent<NetLauncher>();
            EditorUtility.SetDirty(nm);

            var game = new GameObject("SkylashGame");
            game.AddComponent<SkylashGame>();

            // Saved with the scene so build-time shader stripping keeps the fog variants used at runtime.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = SkyDome.FogColor;
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 700f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.65f, 0.8f);
            RenderSettings.ambientEquatorColor = new Color(0.7f, 0.6f, 0.55f);
            RenderSettings.ambientGroundColor = new Color(0.4f, 0.34f, 0.32f);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            SessionState.SetBool("SkylashOpened", true);
        }

        static void ConfigurePlayerSettings()
        {
            PlayerSettings.productName = "Skylash";
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.forceSingleInstance = false;
            if (PlayerSettings.colorSpace != ColorSpace.Linear) PlayerSettings.colorSpace = ColorSpace.Linear; // the look is tuned for linear lighting
        }
    }
}
