using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Title-screen character: the selected kit stands on the spire ring at golden hour while the menu is open.
    /// Rebuilt whenever the kit selection changes.
    /// </summary>
    public class MenuShowcase : MonoBehaviour
    {
        public static MenuShowcase Instance;

        CharacterRig m_Rig;
        KitId m_Kit = (KitId)255;
        Transform m_Root;
        float m_SwapTime = -9f;

        public static MenuShowcase Create(Transform parent)
        {
            var go = new GameObject("MenuShowcase");
            go.transform.SetParent(parent, false);
            return go.AddComponent<MenuShowcase>();
        }

        void Awake()
        {
            Instance = this;
            m_Root = new GameObject("ShowcaseCharacter").transform;
            m_Root.SetParent(transform, false);
            m_Root.position = ArenaBuilder.ShowcasePoint;
        }

        public static Color ColorFor(KitId kit) => Kits.PlayerColor(kit == KitId.TwinAnchor ? 0 : kit == KitId.WebSlinger ? 3 : 2);

        void LateUpdate()
        {
            bool show = PlayerNet.Local == null;
            m_Root.gameObject.SetActive(show);
            if (!show) return;

            KitId kit = GameSettings.Kit;
            if (kit != m_Kit || m_Rig == null)
            {
                m_Kit = kit;
                if (m_Rig != null) m_Rig.Destroy();
                m_Rig = CharacterRig.Build(m_Root, kit, ColorFor(kit));
                m_SwapTime = Time.time;
                FX.Ring(m_Root.position + Vector3.up, 3.5f, new Color(1f, 1f, 1f, 0.8f));
                FX.GroundRing(m_Root.position, 4f, Kits.Info(kit).Accent);
            }

            float t = Time.time;
            Vector3 toCam = ArenaBuilder.ShowcaseCamera - ArenaBuilder.ShowcasePoint;
            toCam.y = 0f;
            float yaw = Quaternion.LookRotation(toCam).eulerAngles.y + Mathf.Sin(t * 0.5f) * 22f;
            m_Root.rotation = Quaternion.Euler(0f, yaw, 0f);

            Pose p = Pose.Stance(kit, Mathf.Sin(t * 2.2f));
            // a little flourish right after switching kits
            float k = Mathf.Clamp01(1f - (t - m_SwapTime) / 0.6f);
            if (k > 0f)
            {
                p.Crouch += k * 0.12f;
                p.ShL.z -= k * 40f;
                p.ShR.z += k * 40f;
            }
            m_Rig.ApplyPose(p);
            m_Rig.ApplyCloth(0.15f + 0.1f * Mathf.Sin(t * 1.3f), Mathf.Sin(t * 7f) * 0.3f);
            m_Rig.Model.localScale = Vector3.one * (1f + k * 0.08f);
        }
    }
}
