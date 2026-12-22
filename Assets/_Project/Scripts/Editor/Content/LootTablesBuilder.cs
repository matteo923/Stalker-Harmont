using Harmont.Items;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Tools/Harmont/Build Loot Tables : crée ou met à jour les tables de butin (Vautour, Civil, Caisse) dans
    /// ScriptableObjects/Items/Loot. Réexécutable : les assets existants gardent leur GUID.
    /// Les objets viennent de Build Items, à lancer avant.
    /// </summary>
    public static class LootTablesBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Loot Tables";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";
        const string LootFolder = ItemsFolder + "/Loot";

        readonly struct Line
        {
            public readonly string ItemFile;
            public readonly float Chance;
            public readonly int Min;
            public readonly int Max;

            public Line(string itemFile, float chance, int min, int max)
            {
                ItemFile = itemFile;
                Chance = chance;
                Min = min;
                Max = max;
            }
        }

        [MenuItem(MenuPath)]
        public static void Run()
        {
            if (!AssetDatabase.IsValidFolder(LootFolder)) AssetDatabase.CreateFolder(ItemsFolder, "Loot");

            // Pillard armé : surtout des munitions, parfois de quoi se soigner, rarement un artefact commun.
            bool ok = Build("LootTable_Vautour", 1301,
                new Line("Item_PistolAmmo", 0.7f, 4, 16),
                new Line("Item_RifleAmmo", 0.35f, 5, 20),
                new Line("Item_ShotgunShells", 0.25f, 2, 6),
                new Line("Item_Bandage", 0.4f, 1, 2),
                new Line("Item_Medkit", 0.1f, 1, 1),
                new Line("Item_Scrap", 0.3f, 1, 2),
                new Line("Artifact_Goutte", 0.05f, 1, 1));

            // Civil : presque rien, quasiment pas de munitions.
            ok &= Build("LootTable_Civil", 1302,
                new Line("Item_Bandage", 0.35f, 1, 1),
                new Line("Item_Scrap", 0.25f, 1, 1),
                new Line("Item_PistolAmmo", 0.1f, 2, 6),
                new Line("Item_Medkit", 0.05f, 1, 1));

            // Caisse : ferraille fréquente, provisions en plus grande quantité.
            ok &= Build("LootTable_Caisse", 1303,
                new Line("Item_Scrap", 0.6f, 1, 3),
                new Line("Item_PistolAmmo", 0.5f, 8, 24),
                new Line("Item_RifleAmmo", 0.3f, 10, 30),
                new Line("Item_ShotgunShells", 0.3f, 4, 10),
                new Line("Item_Bandage", 0.5f, 1, 3),
                new Line("Item_Medkit", 0.25f, 1, 1));

            AssetDatabase.SaveAssets();
            if (ok) Debug.Log($"[Harmont] Build Loot Tables : 3 tables à jour dans {LootFolder}.");
        }

        static bool Build(string file, int seed, params Line[] lines)
        {
            var items = new ItemData[lines.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                string itemPath = $"{ItemsFolder}/{lines[i].ItemFile}.asset";
                items[i] = AssetDatabase.LoadAssetAtPath<ItemData>(itemPath);
                if (items[i] != null) continue;
                Debug.LogError($"[Harmont] Build Loot Tables : {itemPath} introuvable, {file} ignorée ; lancez d'abord Tools/Harmont/Build Items.");
                return false;
            }

            string path = $"{LootFolder}/{file}.asset";
            var table = AssetDatabase.LoadAssetAtPath<LootTable>(path);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<LootTable>();
                AssetDatabase.CreateAsset(table, path);
            }

            var so = new SerializedObject(table);
            so.FindProperty("seed").intValue = seed;
            SerializedProperty entries = so.FindProperty("entries");
            entries.arraySize = lines.Length;
            for (int i = 0; i < lines.Length; i++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("item").objectReferenceValue = items[i];
                entry.FindPropertyRelative("chance").floatValue = lines[i].Chance;
                entry.FindPropertyRelative("minAmount").intValue = lines[i].Min;
                entry.FindPropertyRelative("maxAmount").intValue = lines[i].Max;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(table);
            return true;
        }
    }
}
