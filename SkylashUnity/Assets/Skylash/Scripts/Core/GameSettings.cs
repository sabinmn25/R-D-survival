using UnityEngine;

namespace Skylash
{
    /// <summary>Local player preferences, persisted with PlayerPrefs.</summary>
    public static class GameSettings
    {
        public static string PlayerName = "";
        public static Loadout Loadout = Loadout.Default;
        public static float Sensitivity = 1f;   // 0.2 .. 3
        public static float Volume = 0.8f;      // 0 .. 1
        public static float CameraShake = 1f;   // 0 .. 1 (motion comfort)
        public static bool InvertY;
        public static string LastIp = "127.0.0.1";
        public static string LastPort = "7777";
        public static string LastCode = "";

        static bool s_Loaded;

        public static void Load()
        {
            if (s_Loaded) return;
            s_Loaded = true;
            PlayerName = PlayerPrefs.GetString("sk_name", "");
            if (string.IsNullOrWhiteSpace(PlayerName)) PlayerName = "Player" + Random.Range(100, 999);
            Loadout = Loadout.Unpack((uint)PlayerPrefs.GetInt("sk_loadout", (int)Loadout.Default.Pack()));
            if (Loadout.Skill1 == Loadout.Skill2) Loadout.Skill2 = (SkillId)(((int)Loadout.Skill1 + 1) % Arsenal.SkillCount);
            Sensitivity = PlayerPrefs.GetFloat("sk_sens", 1f);
            Volume = PlayerPrefs.GetFloat("sk_vol", 0.8f);
            CameraShake = PlayerPrefs.GetFloat("sk_shake", 1f);
            InvertY = PlayerPrefs.GetInt("sk_invy", 0) == 1;
            LastIp = PlayerPrefs.GetString("sk_ip", "127.0.0.1");
            LastPort = PlayerPrefs.GetString("sk_port", "7777");
            LastCode = PlayerPrefs.GetString("sk_code", "");
            AudioListener.volume = Volume;
        }

        public static void Save()
        {
            PlayerPrefs.SetString("sk_name", PlayerName);
            PlayerPrefs.SetInt("sk_loadout", (int)Loadout.Pack());
            PlayerPrefs.SetFloat("sk_sens", Sensitivity);
            PlayerPrefs.SetFloat("sk_vol", Volume);
            PlayerPrefs.SetFloat("sk_shake", CameraShake);
            PlayerPrefs.SetInt("sk_invy", InvertY ? 1 : 0);
            PlayerPrefs.SetString("sk_ip", LastIp);
            PlayerPrefs.SetString("sk_port", LastPort);
            PlayerPrefs.SetString("sk_code", LastCode);
            PlayerPrefs.Save();
            AudioListener.volume = Volume;
        }

        public static string SafeName
        {
            get
            {
                string n = string.IsNullOrWhiteSpace(PlayerName) ? "Player" : PlayerName.Trim();
                // FixedString32Bytes holds 29 UTF-8 bytes; Hangul is 3 bytes per syllable.
                while (System.Text.Encoding.UTF8.GetByteCount(n) > 29) n = n.Substring(0, n.Length - 1);
                return n;
            }
        }
    }
}
