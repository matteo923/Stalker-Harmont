using Harmont.UI;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Couches de la carte du PDA, créées ou mises à jour (GUID conservé) par Build HUD. Le script fait foi.
    /// Une nouvelle couche s'ajoute à <see cref="Save"/>, puis Build HUD est relancé.
    /// </summary>
    public static class MapLayersBuilder
    {
        const string Folder = "Assets/_Project/ScriptableObjects/UI";
        public const string QuestsPath = Folder + "/MapLayer_Quests.asset";
        public const string SitesPath = Folder + "/MapLayer_Sites.asset";
        public const string TrailPath = Folder + "/MapLayer_Trail.asset";

        /// <summary>Toutes les couches, dans l'ordre affiché.</summary>
        public static MapLayer[] Save() => new[]
        {
            SaveLayer(QuestsPath, "Quêtes", new Color(1f, 0.82f, 0.2f), false),
            SaveLayer(SitesPath, "Sites", new Color(0.45f, 0.8f, 1f), true),
            SaveLayer(TrailPath, "Piste de Kowalski", new Color(1f, 0.45f, 0.35f), false),
        };

        static MapLayer SaveLayer(string path, string label, Color color, bool discoveredOnly)
        {
            var layer = AssetDatabase.LoadAssetAtPath<MapLayer>(path);
            if (layer == null)
            {
                TestRoomBuilder.EnsureFolder(Folder);
                layer = ScriptableObject.CreateInstance<MapLayer>();
                AssetDatabase.CreateAsset(layer, path);
            }
            var so = new SerializedObject(layer);
            so.FindProperty("label").stringValue = label;
            so.FindProperty("color").colorValue = color;
            so.FindProperty("discoveredOnly").boolValue = discoveredOnly;
            so.ApplyModifiedPropertiesWithoutUndo();
            return layer;
        }
    }
}
