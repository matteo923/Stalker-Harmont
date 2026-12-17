using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Applique les réglages projet de base. Réexécutable : ne modifie que ce qui diffère.
    /// </summary>
    [NoAutoStaticsCleanup] // tableaux en lecture seule : aucun état à réinitialiser
    public static class ProjectSettingsBuilder
    {
        const string MenuPath = "Tools/Harmont/Setup Project";
        const int FirstUserLayer = 8;

        static readonly string[] Layers =
        {
            "Player", "Environment", "Anomaly", "Projectile", "NPC", "Visitor", "Interactable"
        };

        // Paires de layers qui ne doivent pas entrer en collision.
        static readonly (string a, string b)[] IgnoredCollisions =
        {
            ("Projectile", "Player"),
            ("Projectile", "Projectile")
        };

        [MenuItem(MenuPath)]
        public static void Run()
        {
            int changes = 0;
            changes += ApplyColorSpace();
            changes += ApplyLayers();
            changes += ApplyCollisionMatrix();

            if (changes > 0)
                AssetDatabase.SaveAssets();

            Debug.Log($"[Harmont] Setup Project : {changes} modification(s).");
        }

        static int ApplyColorSpace()
        {
            if (PlayerSettings.colorSpace == ColorSpace.Linear)
                return 0;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            return 1;
        }

        static int ApplyLayers()
        {
            var tagManager = new SerializedObject(
                AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            int changes = 0;

            foreach (string name in Layers)
            {
                if (FindLayer(layers, name) >= 0)
                    continue;

                int slot = FindFreeSlot(layers);
                if (slot < 0)
                {
                    Debug.LogError($"[Harmont] Aucun slot de layer libre pour « {name} ».");
                    continue;
                }

                layers.GetArrayElementAtIndex(slot).stringValue = name;
                changes++;
            }

            if (changes > 0)
                tagManager.ApplyModifiedPropertiesWithoutUndo();
            return changes;
        }

        static int FindLayer(SerializedProperty layers, string name)
        {
            for (int i = 0; i < layers.arraySize; i++)
                if (layers.GetArrayElementAtIndex(i).stringValue == name)
                    return i;
            return -1;
        }

        static int FindFreeSlot(SerializedProperty layers)
        {
            for (int i = FirstUserLayer; i < layers.arraySize; i++)
                if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue))
                    return i;
            return -1;
        }

        static int ApplyCollisionMatrix()
        {
            int changes = 0;
            foreach (var (a, b) in IgnoredCollisions)
            {
                int la = LayerMask.NameToLayer(a);
                int lb = LayerMask.NameToLayer(b);
                if (la < 0 || lb < 0)
                {
                    Debug.LogError($"[Harmont] Layer introuvable : {a} / {b}.");
                    continue;
                }

                if (Physics.GetIgnoreLayerCollision(la, lb))
                    continue;
                Physics.IgnoreLayerCollision(la, lb, true);
                changes++;
            }
            return changes;
        }
    }
}
