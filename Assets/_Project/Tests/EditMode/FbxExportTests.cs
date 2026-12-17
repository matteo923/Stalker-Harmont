using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>
    /// Vérifie l'export FBX de harmont_common.export_fbx sur le cube de test
    /// (Blender/Scripts/make_test_cube.py) : rotation 0, échelle 1, taille 1 m, avant vers +Z.
    /// </summary>
    public class FbxExportTests
    {
        const string CubePath = "Assets/_Project/Art/Models/Test/SM_TestCube.fbx";
        const string ArrowName = "SM_TestCube_Arrow";
        const float Tolerance = 1e-3f;

        GameObject _root;

        [SetUp]
        public void Load()
        {
            _root = AssetDatabase.LoadAssetAtPath<GameObject>(CubePath);
            Assert.IsNotNull(_root, $"{CubePath} introuvable : lancer make_test_cube.py");
        }

        static void AssertIdentity(Transform t)
        {
            Assert.That(Quaternion.Angle(t.localRotation, Quaternion.identity), Is.LessThan(0.01f),
                $"{t.name} : rotation {t.localEulerAngles} au lieu de 0");
            Assert.That(Vector3.Distance(t.localScale, Vector3.one), Is.LessThan(Tolerance),
                $"{t.name} : échelle {t.localScale} au lieu de 1");
        }

        static Bounds MeshBounds(Transform t)
        {
            var filter = t.GetComponent<MeshFilter>();
            Assert.IsNotNull(filter, $"{t.name} : MeshFilter manquant");
            return filter.sharedMesh.bounds;
        }

        [Test]
        public void Cube_HasZeroRotationAndUnitScale()
        {
            AssertIdentity(_root.transform);
            Assert.AreEqual("SM_TestCube", _root.name);
            var arrow = _root.transform.Find(ArrowName);
            Assert.IsNotNull(arrow, $"{ArrowName} manquant sous le cube");
            AssertIdentity(arrow);
        }

        [Test]
        public void Cube_IsOneMeterWithOriginOnGround()
        {
            var bounds = MeshBounds(_root.transform);
            Assert.That(Vector3.Distance(bounds.size, Vector3.one), Is.LessThan(Tolerance),
                $"taille {bounds.size} au lieu de 1 m");
            Assert.That(bounds.min.y, Is.EqualTo(0f).Within(Tolerance), "origine pas au sol");
            Assert.That(bounds.center.x, Is.EqualTo(0f).Within(Tolerance));
            Assert.That(bounds.center.z, Is.EqualTo(0f).Within(Tolerance));
        }

        [Test]
        public void Arrow_PointsForwardPlusZ()
        {
            var arrow = _root.transform.Find(ArrowName);
            Assert.IsNotNull(arrow);
            var bounds = MeshBounds(arrow);
            Vector3 min = arrow.localPosition + bounds.min;
            Vector3 max = arrow.localPosition + bounds.max;

            Assert.That(min.z, Is.GreaterThan(0.5f - Tolerance), "flèche pas devant la face +Z");
            Assert.That(max.z, Is.EqualTo(0.9f).Within(Tolerance), "pointe attendue à z = 0,9 m");
            Assert.That((min.y + max.y) * 0.5f, Is.EqualTo(0.5f).Within(Tolerance), "flèche pas à mi-hauteur");

            // La pointe (sommet le plus avancé) est sur l'axe : elle pointe vers +Z, pas en biais.
            var mesh = arrow.GetComponent<MeshFilter>().sharedMesh;
            Vector3 tip = Vector3.zero;
            float best = float.MinValue;
            foreach (var v in mesh.vertices)
                if (v.z > best) { best = v.z; tip = v; }
            Vector3 tipLocal = arrow.localPosition + tip;
            Assert.That(tipLocal.x, Is.EqualTo(0f).Within(Tolerance));
            Assert.That(tipLocal.y, Is.EqualTo(0.5f).Within(Tolerance));
        }
    }
}
