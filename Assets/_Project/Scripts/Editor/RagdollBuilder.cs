using System.Collections.Generic;
using System.Linq;
using Harmont.Combat;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Ajoute le <see cref="Ragdoll"/> d'un personnage en pose en T, à l'origine : 16 membres mesurés sur les sommets du
    /// maillage (sac à dos et équipement compris), masses et limites d'un adulte de 80 kg. Appelé par Build Player et Build
    /// NPC Stalker ; crée RagdollConfig s'il manque.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class RagdollBuilder
    {
        const string ConfigFolder = "Assets/_Project/ScriptableObjects/Combat";
        public const string ConfigPath = ConfigFolder + "/RagdollConfig.asset";
        /// <summary>Part des sommets ignorée à chaque extrémité : sangles et détails qui dépassent.</summary>
        const float Trim = 0.02f;
        /// <summary>Épaisseur (m) gardée derrière la colonne : un sac à dos se tasse sous le poids du corps.</summary>
        const float MaxBack = 0.3f;

        struct Spec
        {
            public HumanBodyBones bone;
            public int parent;
            public Ragdoll.Shape shape;
            public float mass, minFlex, maxFlex, twist, swing, tone, buckle, maxRadius;
            /// <summary>Axe de flexion et axe long, repère du personnage.</summary>
            public Vector3 hinge, along;
            public bool leg;
            public float ballDrop;
        }

        static List<Spec> Specs()
        {
            var list = new List<Spec>
            {
                new() { bone = HumanBodyBones.Hips, parent = -1, mass = 13f },
                Trunk(HumanBodyBones.Spine, 0, 11f, -12f, 30f, 15f, 12f, 260f, 0.12f),
                Trunk(HumanBodyBones.Chest, 1, 20f, -12f, 30f, 15f, 12f, 260f, 0.12f),
                Trunk(HumanBodyBones.Head, 2, 5.5f, -30f, 45f, 50f, 30f, 25f, 0.25f),
            };
            for (int side = -1; side <= 1; side += 2)
            {
                bool left = side < 0;
                // Bras en croix : la flexion ramène l'avant-bras vers l'avant.
                Vector3 hinge = left ? Vector3.up : Vector3.down, arm = Vector3.right * side;
                int upper = list.Count;
                Spec shoulder = Limb(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, 2, 2.2f, -40f, 110f, 70f, 65f, 18f, hinge, arm, 0.07f);
                shoulder.ballDrop = 35f;
                list.Add(shoulder);
                list.Add(Limb(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm, upper, 1.3f, 0f, 140f, 70f, 6f, 10f, hinge, arm, 0.055f));
                Spec hand = Limb(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, upper + 1, 0.5f, -40f, 60f, 25f, 50f, 3f, hinge, arm, 0f);
                hand.shape = Ragdoll.Shape.Box;
                list.Add(hand);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                bool left = side < 0;
                int upper = list.Count;
                // Jambes : flexion positive du genou (tibia en arrière), négative de la hanche (cuisse en avant).
                list.Add(Leg(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, 0, 7.5f, -110f, 20f, 30f, 38f, 130f, -0.5f, 0.09f));
                list.Add(Leg(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg, upper, 3.4f, 0f, 135f, 8f, 5f, 110f, 1f, 0.07f));
                Spec foot = Leg(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot, upper + 1, 1.2f, -25f, 40f, 12f, 15f, 25f, 0f, 0f);
                foot.shape = Ragdoll.Shape.Box;
                list.Add(foot);
            }
            return list;
        }

        static Spec Trunk(HumanBodyBones bone, int parent, float mass, float min, float max, float twist, float swing, float tone, float buckle) => new()
        {
            bone = bone, parent = parent, mass = mass, minFlex = min, maxFlex = max, twist = twist, swing = swing, tone = tone,
            buckle = buckle, hinge = Vector3.right, along = Vector3.up,
        };

        static Spec Limb(HumanBodyBones bone, int parent, float mass, float min, float max, float twist, float swing, float tone,
            Vector3 hinge, Vector3 along, float maxRadius) => new()
        {
            bone = bone, parent = parent, mass = mass, minFlex = min, maxFlex = max, twist = twist, swing = swing, tone = tone,
            hinge = hinge, along = along, maxRadius = maxRadius, shape = Ragdoll.Shape.CapsuleX,
        };

        static Spec Leg(HumanBodyBones bone, int parent, float mass, float min, float max, float twist, float swing, float tone, float buckle, float maxRadius) => new()
        {
            bone = bone, parent = parent, mass = mass, minFlex = min, maxFlex = max, twist = twist, swing = swing, tone = tone,
            buckle = buckle, hinge = Vector3.right, along = Vector3.down, maxRadius = maxRadius, shape = Ragdoll.Shape.CapsuleY, leg = true,
        };

        /// <summary>Ajoute et remplit le composant ; null si un os manque.</summary>
        internal static Ragdoll Add(GameObject root, Animator animator)
        {
            var config = AssetDatabase.LoadAssetAtPath<RagdollConfig>(ConfigPath);
            if (config == null)
            {
                TestRoomBuilder.EnsureFolder(ConfigFolder);
                config = ScriptableObject.CreateInstance<RagdollConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            List<Spec> specs = Specs();
            Transform[] bones = specs.Select(s => PlayerPrefabBuilder.FindBone(animator, s.bone)).ToArray();
            var skins = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (bones.Any(b => b == null) || skins.Length == 0)
            {
                Debug.LogError("[Harmont] Ragdoll : os ou maillage du personnage introuvables.");
                return null;
            }
            Dictionary<Transform, int> owners = Owners(skins, bones);
            List<Vector3>[] points = Points(skins, owners, bones.Length, root.transform);

            var ragdoll = root.AddComponent<Ragdoll>();
            var so = new SerializedObject(ragdoll);
            so.FindProperty("config").objectReferenceValue = config;
            so.FindProperty("animator").objectReferenceValue = animator;
            Transform[] skeleton = skins.SelectMany(s => s.bones).Distinct().ToArray();
            SerializedProperty skeletonProp = so.FindProperty("skeleton");
            skeletonProp.arraySize = skeleton.Length;
            for (int i = 0; i < skeleton.Length; i++) skeletonProp.GetArrayElementAtIndex(i).objectReferenceValue = skeleton[i];

            SerializedProperty parts = so.FindProperty("parts");
            parts.arraySize = specs.Count;
            for (int i = 0; i < specs.Count; i++)
            {
                Spec spec = specs[i];
                Bounds bounds = Fit(points[i], root.transform.InverseTransformPoint(bones[i].position));
                if (bounds.min.z < -MaxBack) bounds.SetMinMax(new Vector3(bounds.min.x, bounds.min.y, -MaxBack), bounds.max);
                Vector3 center = bounds.center, size = bounds.size;
                if (spec.maxRadius > 0f)
                {
                    // Capsule centrée sur l'os : l'équipement d'un seul côté ne la décale pas.
                    center = Vector3.Scale(center, spec.shape == Ragdoll.Shape.CapsuleX ? Vector3.right : Vector3.up);
                    float cross = spec.shape == Ragdoll.Shape.CapsuleX ? size.y : size.x;
                    size.z = Mathf.Min((cross + size.z) * 0.5f, spec.maxRadius * 2f);
                }
                SerializedProperty part = parts.GetArrayElementAtIndex(i);
                part.FindPropertyRelative("bone").objectReferenceValue = bones[i];
                part.FindPropertyRelative("parent").intValue = spec.parent;
                part.FindPropertyRelative("frame").quaternionValue = Quaternion.Inverse(bones[i].rotation) * root.transform.rotation;
                part.FindPropertyRelative("shape").enumValueIndex = (int)spec.shape;
                part.FindPropertyRelative("center").vector3Value = center;
                part.FindPropertyRelative("size").vector3Value = size;
                part.FindPropertyRelative("mass").floatValue = spec.mass;
                part.FindPropertyRelative("hinge").vector3Value = spec.hinge;
                part.FindPropertyRelative("twist").vector3Value = spec.along;
                part.FindPropertyRelative("minFlex").floatValue = spec.minFlex;
                part.FindPropertyRelative("maxFlex").floatValue = spec.maxFlex;
                part.FindPropertyRelative("maxTwist").floatValue = spec.twist;
                part.FindPropertyRelative("maxSwing").floatValue = spec.swing;
                part.FindPropertyRelative("tone").floatValue = spec.tone;
                part.FindPropertyRelative("buckle").floatValue = spec.buckle;
                part.FindPropertyRelative("leg").boolValue = spec.leg;
                part.FindPropertyRelative("ballDrop").floatValue = spec.ballDrop;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return ragdoll;
        }

        /// <summary>Membre auquel appartient chaque os : lui-même, ou son premier ancêtre qui en est un.</summary>
        static Dictionary<Transform, int> Owners(SkinnedMeshRenderer[] skins, Transform[] bones)
        {
            var owners = new Dictionary<Transform, int>();
            foreach (Transform bone in skins.SelectMany(s => s.bones).Distinct())
                for (Transform t = bone; t != null; t = t.parent)
                {
                    int index = System.Array.IndexOf(bones, t);
                    if (index < 0) continue;
                    owners[bone] = index;
                    break;
                }
            return owners;
        }

        /// <summary>Sommets de chaque membre (os dominant), dans le repère du personnage en pose en T.</summary>
        static List<Vector3>[] Points(SkinnedMeshRenderer[] skins, Dictionary<Transform, int> owners, int count, Transform root)
        {
            var points = new List<Vector3>[count];
            for (int i = 0; i < count; i++) points[i] = new List<Vector3>();
            foreach (SkinnedMeshRenderer skin in skins)
            {
                Mesh mesh = skin.sharedMesh;
                Vector3[] vertices = mesh.vertices;
                BoneWeight[] weights = mesh.boneWeights;
                Matrix4x4[] matrices = skin.bones.Select((b, i) => root.worldToLocalMatrix * b.localToWorldMatrix * mesh.bindposes[i]).ToArray();
                for (int v = 0; v < vertices.Length; v++)
                {
                    int bone = weights[v].boneIndex0; // influences triées : la première domine
                    if (owners.TryGetValue(skin.bones[bone], out int part))
                        points[part].Add(matrices[bone].MultiplyPoint3x4(vertices[v]));
                }
            }
            return points;
        }

        /// <summary>Boîte des sommets, extrémités rognées, relative à l'os.</summary>
        static Bounds Fit(List<Vector3> points, Vector3 origin)
        {
            Vector3 min = Vector3.one * -0.04f, max = Vector3.one * 0.04f;
            if (points.Count > 20)
                for (int axis = 0; axis < 3; axis++)
                {
                    float[] sorted = points.Select(p => p[axis] - origin[axis]).OrderBy(x => x).ToArray();
                    int cut = Mathf.FloorToInt(sorted.Length * Trim);
                    min[axis] = sorted[cut];
                    max[axis] = sorted[sorted.Length - 1 - cut];
                }
            var bounds = new Bounds();
            bounds.SetMinMax(min, max);
            return bounds;
        }
    }
}
