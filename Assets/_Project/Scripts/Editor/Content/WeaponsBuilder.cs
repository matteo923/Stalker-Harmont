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
                Animation = WeaponAnimationSet.Pistol
            },
            new WeaponSpec
            {
                File = "Weapon_AssaultRifle", Id = "rifle_ak74", Name = "Fusil d'assaut AK-74",
                Description = "Fusil d'assaut de l'armée soviétique, crosse en bois et garde-main bakélite. Trente coups de 5,45x39 en rafale, fiable dans la boue comme dans le gel.",
                Damage = 34f, PelletsPerShot = 1, FireRateRpm = 600f, Range = 120f, NoiseRadius = 40f,
                // Rechargement animé : prêt à 2,45 s (Reloading) ; ReloadTime = délai de secours.
                MagazineSize = 30, ReloadTime = 2.8f, AmmoFile = "Item_RifleAmmo",
                Spread = 0.8f, RecoilVertical = 1.6f, RecoilHorizontal = 0.6f, RecoilRecoveryTime = 0.2f,
                Animation = WeaponAnimationSet.Rifle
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
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(weapon);
            return true;
        }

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
