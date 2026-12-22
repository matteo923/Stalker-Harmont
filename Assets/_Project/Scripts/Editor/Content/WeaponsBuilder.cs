using Harmont.Combat;
using Harmont.Items;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Tools/Harmont/Build Weapons : crée ou met à jour les armes (WeaponData) dans ScriptableObjects/Weapons,
    /// reliées à leur munition (ItemData créée par Build Items)
    /// et à ScriptableObjects/Combat/CombatBalance (créé si absent, réglages conservés sinon). Réexécutable : les assets existants gardent leur GUID.
    /// </summary>
    public static class WeaponsBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Weapons";
        const string WeaponsFolder = "Assets/_Project/ScriptableObjects/Weapons";
        const string CombatFolder = "Assets/_Project/ScriptableObjects/Combat";
        const string BalancePath = CombatFolder + "/CombatBalance.asset";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";

        sealed class WeaponSpec
        {
            public string File;
            public string Id;
            public string Name;
            public string Description;
            public float Damage;
            public int PelletsPerShot;
            public float FireRateRpm;
            public float Range;
            public float NoiseRadius;
            public int MagazineSize;
            public float ReloadTime;
            public string AmmoFile;
            public float Spread;
            public float RecoilVertical;
            public float RecoilHorizontal;
            public float RecoilRecoveryTime;
            public WeaponAnimationSet Animation;
            public bool Automatic;
            public Vector3 SupportHand;      // poignet gauche, repère de l'arme (m)
            public Vector3 SupportFingers;   // direction des doigts
            public Vector3 SupportThumb;     // direction du pouce
            public Vector3 AimPosition;      // place en visée depuis l'épaule droite (droite, haut, avant)
            public float RecoilKick;         // recul de l'arme dans les mains (m)
            public Vector3 CasingPort;       // fenêtre d'éjection (relevée sur le modèle), repère de l'arme (m)
            public Vector2 CasingSize;       // rayon et longueur de la douille (m)
            public MagazineChange Magazine;  // échange de chargeur (s du clip, m, repère de l'arme)
        }

        static readonly WeaponSpec[] Specs =
        {
            new WeaponSpec
            {
                File = "Weapon_Pistol", Id = "pistol_pm", Name = "Pistolet PM",
                Description = "Pistolet de service soviétique, compact et rustique. Huit coups de 9x18, peu de recul, peu de portée.",
                Damage = 25f, PelletsPerShot = 1, FireRateRpm = 240f, Range = 40f, NoiseRadius = 40f,
                // Rechargement animé : prêt à 1,55 s (Pistol_Reload) ; ReloadTime = délai de secours.
                MagazineSize = 8, ReloadTime = 1.8f, AmmoFile = "Item_PistolAmmo",
                Spread = 1.5f, RecoilVertical = 0.8f, RecoilHorizontal = 0.25f, RecoilRecoveryTime = 0.12f,
                Animation = WeaponAnimationSet.Pistol,
                // Main gauche en coupe autour des doigts de la main droite.
                SupportHand = new Vector3(-0.05f, -0.005f, -0.082f), SupportFingers = new Vector3(0.05f, -0.2f, 1f),
                SupportThumb = Vector3.up, AimPosition = new Vector3(-0.08f, 0.1f, 0.45f), RecoilKick = 0.02f,
                CasingPort = new Vector3(0.013f, 0.056f, 0.047f), CasingSize = new Vector2(0.005f, 0.018f), // 9x18
                // Paume sous le talon, chargeur tiré dans l'axe de la poignée ; glissière ensuite (clip).
                Magazine = new MagazineChange
                {
                    grab = 0.25f, pulled = 0.42f, stowed = 0.64f, taken = 0.8f, presented = 1.04f, seated = 1.18f, released = 1.34f,
                    handPosition = new Vector3(-0.035f, -0.015f, -0.065f), handEuler = HandEuler(new Vector3(0.2f, -0.19f, 1f), new Vector3(0f, 0.98f, 0.19f)),
                    pullOffset = new Vector3(0f, -0.075f, -0.014f)
                }
            },
            new WeaponSpec
            {
                File = "Weapon_AssaultRifle", Id = "rifle_ak74", Name = "Fusil d'assaut AK-74",
                Description = "Fusil d'assaut de l'armée soviétique, crosse en bois et garde-main bakélite. Trente coups de 5,45x39 en rafale, fiable dans la boue comme dans le gel.",
                Damage = 34f, PelletsPerShot = 1, FireRateRpm = 600f, Range = 120f, NoiseRadius = 40f,
                // Rechargement animé : prêt à 2,45 s (Reloading) ; ReloadTime = délai de secours.
                MagazineSize = 30, ReloadTime = 2.8f, AmmoFile = "Item_RifleAmmo",
                Spread = 0.8f, RecoilVertical = 1.6f, RecoilHorizontal = 0.6f, RecoilRecoveryTime = 0.2f,
                Animation = WeaponAnimationSet.Rifle, Automatic = true,
                // Paume sous le garde-main, doigts vers la droite, pouce vers le canon ; crosse à l'épaule.
                SupportHand = new Vector3(-0.078f, 0.046f, 0.225f), SupportFingers = new Vector3(0.87f, 0f, 0.5f),
                SupportThumb = new Vector3(-0.5f, 0f, 0.87f), AimPosition = new Vector3(0f, -0.09f, 0.36f), RecoilKick = 0.015f,
                CasingPort = new Vector3(0.014f, 0.1f, 0.15f), CasingSize = new Vector2(0.005f, 0.0395f), // 5,45x39
                // Main à gauche du chargeur, doigts devant ; il bascule vers l'avant pour sortir ; levier ensuite (clip).
                Magazine = new MagazineChange
                {
                    grab = 0.42f, pulled = 0.66f, stowed = 1f, taken = 1.2f, presented = 1.52f, seated = 1.7f, released = 1.92f,
                    handPosition = new Vector3(-0.04f, -0.027f, -0.062f), handEuler = HandEuler(new Vector3(0f, 0.4f, 0.9f), new Vector3(0f, 0.9f, -0.4f)),
                    pullOffset = new Vector3(0f, -0.13f, 0.04f), pullEuler = new Vector3(-20f, 0f, 0f)
                }
            },
        };

        [MenuItem(MenuPath)]
        public static void Run()
        {
            EnsureFolder(WeaponsFolder);
            CombatBalance balance = LoadOrCreateBalance();
            int built = 0;
            foreach (var spec in Specs)
                if (BuildWeapon(spec, balance)) built++;
            AssetDatabase.SaveAssets();
            Debug.Log($"[Harmont] Build Weapons : {built}/{Specs.Length} armes à jour dans {WeaponsFolder}.");
        }

        static CombatBalance LoadOrCreateBalance()
        {
            var balance = AssetDatabase.LoadAssetAtPath<CombatBalance>(BalancePath);
            if (balance != null) return balance;
            EnsureFolder(CombatFolder);
            balance = ScriptableObject.CreateInstance<CombatBalance>();
            AssetDatabase.CreateAsset(balance, BalancePath);
            return balance;
        }

        static bool BuildWeapon(WeaponSpec spec, CombatBalance balance)
        {
            string ammoPath = $"{ItemsFolder}/{spec.AmmoFile}.asset";
            var ammo = AssetDatabase.LoadAssetAtPath<ItemData>(ammoPath);
            if (ammo == null)
            {
                Debug.LogError($"[Harmont] Build Weapons : munition {ammoPath} absente ; lancez Tools/Harmont/Build Items puis relancez.");
                return false;
            }

            string path = $"{WeaponsFolder}/{spec.File}.asset";
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(path);
            if (weapon == null)
            {
                weapon = ScriptableObject.CreateInstance<WeaponData>();
                AssetDatabase.CreateAsset(weapon, path);
            }

            var so = new SerializedObject(weapon);
            so.FindProperty("id").stringValue = spec.Id;
            so.FindProperty("displayName").stringValue = spec.Name;
            so.FindProperty("description").stringValue = spec.Description;
            so.FindProperty("balance").objectReferenceValue = balance;
            so.FindProperty("damage").floatValue = spec.Damage;
            so.FindProperty("pelletsPerShot").intValue = spec.PelletsPerShot;
            so.FindProperty("fireRateRpm").floatValue = spec.FireRateRpm;
            so.FindProperty("range").floatValue = spec.Range;
            so.FindProperty("noiseRadius").floatValue = spec.NoiseRadius;
            so.FindProperty("magazineSize").intValue = spec.MagazineSize;
            so.FindProperty("reloadTime").floatValue = spec.ReloadTime;
            so.FindProperty("ammo").objectReferenceValue = ammo;
            so.FindProperty("spreadDegrees").floatValue = spec.Spread;
            so.FindProperty("recoilVertical").floatValue = spec.RecoilVertical;
            so.FindProperty("recoilHorizontal").floatValue = spec.RecoilHorizontal;
            so.FindProperty("recoilRecoveryTime").floatValue = spec.RecoilRecoveryTime;
            so.FindProperty("animationSet").enumValueIndex = (int)spec.Animation;
            so.FindProperty("automatic").boolValue = spec.Automatic;
            so.FindProperty("supportHandPosition").vector3Value = spec.SupportHand;
            so.FindProperty("supportHandEuler").vector3Value =
                Quaternion.LookRotation(spec.SupportFingers, spec.SupportThumb).eulerAngles;
            so.FindProperty("aimPosition").vector3Value = spec.AimPosition;
            so.FindProperty("recoilKick").floatValue = spec.RecoilKick;
            so.FindProperty("casingPort").vector3Value = spec.CasingPort;
            so.FindProperty("casingSize").vector2Value = spec.CasingSize;
            so.FindProperty("magazineChange").boxedValue = spec.Magazine;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(weapon);
            return true;
        }

        static Vector3 HandEuler(Vector3 fingers, Vector3 thumb) => Quaternion.LookRotation(fingers, thumb).eulerAngles;

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            int slash = folder.LastIndexOf('/');
            string parent = folder.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folder.Substring(slash + 1));
        }
    }
}
