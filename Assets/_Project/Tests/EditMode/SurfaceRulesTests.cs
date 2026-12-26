using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Harmont.Tests
{
    /// <summary>
    /// Garde-fous des surfaces dans AnomalyField et Dev_TextureLab : densité de pixels à ±5 % de la cible, arêtes de
    /// 2 m au plus, _AffineAmount de 0,15 au plus. Contrairement à FieldTextureDensityTests, les surfaces ne sont pas
    /// cherchées par nom : tout ce qui est sous Environment est du décor, sauf les groupes d'objets. Un sol ou un mur
    /// ajouté plus tard est donc contrôlé d'office.
    /// </summary>
    public class SurfaceRulesTests
    {
        const float MaxDecorAffine = 0.15f;
        const string FieldPath = "Assets/_Project/Scenes/AnomalyField.unity";
        const string LabPath = "Assets/_Project/Scenes/Dev_TextureLab.unity";
        const string EnvironmentRoot = "Environment";

        /// <summary>Groupes d'objets posés sous Environment par AnomalyFieldBuilder : effets rétro francs permis.</summary>
        static readonly string[] ObjectGroups = { "Props", "StreetLamps" };

        static readonly int AffineId = Shader.PropertyToID("_AffineAmount");

        [Test]
        public void Density_IsWithinFivePercentOfTarget([Values(FieldPath, LabPath)] string scenePath) =>
            ForEachDecorSurface(scenePath, FieldTextureDensityTests.CheckDensity);

        /// <summary>Arêtes mesurées le long des axes du pavé ; la diagonale d'une cellule de 2 m fait 2,83 m.</summary>
        [Test]
        public void Edges_AreTwoMetersAtMost([Values(FieldPath, LabPath)] string scenePath) =>
            ForEachDecorSurface(scenePath, FieldTextureDensityTests.CheckCells);

        [Test]
        public void DecorMaterials_KeepAffineLow([Values(FieldPath, LabPath)] string scenePath) =>
            ForEachDecorSurface(scenePath, surface =>
            {
                foreach (Material material in surface.sharedMaterials)
                {
                    Assert.IsNotNull(material, $"{surface.name} : matériau manquant.");
                    Assert.IsTrue(material.HasFloat(AffineId), $"{surface.name} : {material.name} n'est pas en RetroLit.");
                    Assert.LessOrEqual(material.GetFloat(AffineId), MaxDecorAffine, $"{surface.name} : _AffineAmount de {material.name}.");
                }
            });

        static void ForEachDecorSurface(string scenePath, Action<MeshRenderer> check)
        {
            Scene scene = SceneManager.GetSceneByPath(scenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                List<MeshRenderer> surfaces = FindDecor(scene);
                Assert.IsNotEmpty(surfaces, $"Aucun décor trouvé dans {scenePath}.");
                foreach (MeshRenderer surface in surfaces) check(surface);
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static List<MeshRenderer> FindDecor(Scene scene)
        {
            var result = new List<MeshRenderer>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != EnvironmentRoot) continue;
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    if (!IsObject(renderer.transform)) result.Add(renderer);
            }
            return result;
        }

        static bool IsObject(Transform transform)
        {
            for (Transform t = transform; t != null; t = t.parent)
                if (Array.IndexOf(ObjectGroups, t.name) >= 0) return true;
            return false;
        }
    }
}
