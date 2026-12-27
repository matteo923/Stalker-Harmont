using System.Collections.Generic;
using System.Linq;
using Harmont.Audio;
using Harmont.Items;
using Harmont.Quests;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Q02 dans le secteur 1, posée par Build Sector 1 : le PDA de Marek (WorldItem_PDA_Marek) au pied du grillage d'entrée,
    /// dont le ramassage démarre la quête (QuestCollect_PDA_Marek), et son dernier signal (QuestZone_Signal, étape
    /// « signal ») : un transformateur sur deux poteaux, le corps de Marek dessous et sa radio encore ouverte (RadioSignal).
    /// Corps figé dans la dernière image du clip Die d'AC_Player. Volumes simples, matériaux existants.
    /// </summary>
    [NoAutoStaticsCleanup] // constantes uniquement : aucun état à réinitialiser
    public static class Sector1SignalBuilder
    {
        const string LogPrefix = "[Harmont] Build Sector 1 : ";
        const string MaterialFolder = "Assets/_Project/Art/Materials";
        const string BodyModelPath = "Assets/_Project/Art/Models/Characters/SK_Stalker_NPC.fbx";
        const string InteractableLayer = "Interactable";
        const int SurfaceSeed = 41;

        static readonly Vector3 PdaSize = new(0.1f, 0.025f, 0.17f);
        static readonly Vector3 PdaReach = new(0.3f, 0.16f, 0.34f); // collider plus large, pour le viser
        const float PdaYaw = 25f;

        // Transformateur : poteaux de part et d'autre du corps, cuve au-dessus de la tête du joueur.
        const float PostSpacing = 2.4f;
        const float PostSize = 0.22f;
        const float PostHeight = 4.2f;
        const float DeckHeight = 2.9f;
        static readonly Vector3 TankSize = new(1.05f, 1f, 0.7f);

        // Corps et radio, par rapport au centre du transformateur au sol.
        const float BodyYaw = 115f;
        static readonly Vector3 RadioOffset = new(0.35f, 0f, 0.75f);
        const float RadioYaw = 20f;
        static readonly Vector3 RadioSize = new(0.26f, 0.2f, 0.12f);
        const float RadioRange = 18f;
        static readonly Color GlowColor = new(1f, 0.62f, 0.25f);
        const float GlowIntensity = 0.6f;
        const float GlowRange = 3.5f;

        const float ZoneRadius = 2.5f;

        /// <summary>
        /// Pose le PDA en <paramref name="pdaPosition"/> et le transformateur en <paramref name="signalPosition"/> (au sol).
        /// Renvoie les deux lieux à atteindre ; null, erreur signalée, s'il manque un prérequis.
        /// </summary>
        public static List<Transform> Build(Transform parent, int layer, Vector3 pdaPosition, Vector3 signalPosition)
        {
            int interactable = LayerMask.NameToLayer(InteractableLayer);
            Material metal = LoadMaterial("M_RustedMetal"), wood = LoadMaterial("M_Wood");
            Material dial = LoadMaterial("SaveRadioDial"), cloth = LoadMaterial("SaveRadioCloth");
            if (interactable < 0 || metal == null || wood == null || dial == null || cloth == null)
            {
                Debug.LogError(LogPrefix + $"signal : layer {InteractableLayer} (Setup Project), M_RustedMetal, M_Wood (Build Materials), "
                    + "SaveRadioDial ou SaveRadioCloth (Build Save Radio) manquant.");
                return null;
            }
            QuestData frequency = LastFrequencyBuilder.Save();
            ItemData pda = LastFrequencyBuilder.LoadPda();
            if (frequency == null || pda == null) return null; // erreur déjà signalée

            Transform item = BuildPda(interactable, cloth, dial, pda, pdaPosition);
            // Pas sur le PDA, détruit au ramassage.
            new GameObject("QuestCollect_PDA_Marek").AddComponent<QuestTrigger>()
                .Setup(frequency, QuestStepType.Collect, newStartsQuest: true);

            BuildTransformer(parent, layer, metal, wood, signalPosition);
            if (!BuildBody("Body_Marek", layer, signalPosition, BodyYaw)) return null;
            BuildRadio(layer, metal, cloth, dial, signalPosition + RadioOffset);
            return new List<Transform> { item, BuildZone(frequency, signalPosition) };
        }

        static Material LoadMaterial(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/{name}.mat");

        static Transform BuildPda(int layer, Material shell, Material screen, ItemData pda, Vector3 position)
        {
            var root = new GameObject("WorldItem_PDA_Marek") { layer = layer };
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, PdaYaw, 0f));
            var box = root.AddComponent<BoxCollider>();
            box.center = Vector3.up * (PdaReach.y * 0.5f);
            box.size = PdaReach;
            Part("Shell", root.transform, PrimitiveType.Cube, shell, Vector3.up * (PdaSize.y * 0.5f), PdaSize);
            Part("Screen", root.transform, PrimitiveType.Cube, screen, new Vector3(0f, PdaSize.y, 0.025f),
                new Vector3(PdaSize.x * 0.8f, 0.004f, PdaSize.z * 0.5f));
            root.AddComponent<WorldItem>().Setup(pda, 1);
            return root.transform;
        }

        static void BuildTransformer(Transform parent, int layer, Material metal, Material wood, Vector3 position)
        {
            var root = new GameObject("Transformer") { layer = layer, isStatic = true }.transform;
            root.SetParent(parent, false);
            root.position = position;
            foreach (int side in new[] { -1, 1 })
            {
                SurfaceMeshFactory.Create(side < 0 ? "Post_W" : "Post_E", root, layer, wood,
                    position + new Vector3(side * PostSpacing * 0.5f, PostHeight * 0.5f, 0f),
                    new Vector3(PostSize, PostHeight, PostSize), SurfaceTurns.Half, SurfaceSeed);
                Scenery($"Beam_{side}", PrimitiveType.Cube, wood, new Vector3(0f, DeckHeight, side * 0.2f),
                    new Vector3(PostSpacing + 0.5f, 0.16f, 0.12f));
            }
            float bottom = DeckHeight + 0.08f, top = bottom + TankSize.y;
            Scenery("Tank", PrimitiveType.Cube, metal, new Vector3(0f, bottom + TankSize.y * 0.5f, 0f), TankSize);
            Scenery("Lid", PrimitiveType.Cube, metal, new Vector3(0f, top, 0f), new Vector3(TankSize.x + 0.12f, 0.06f, TankSize.z + 0.12f));
            for (int i = 0; i < 5; i++) // ailettes de refroidissement
                Scenery($"Fin_{i + 1}", PrimitiveType.Cube, metal, new Vector3((i - 2) * 0.2f, bottom + TankSize.y * 0.5f, 0f),
                    new Vector3(0.04f, TankSize.y * 0.75f, TankSize.z + 0.24f));
            Scenery("CrossArm", PrimitiveType.Cube, wood, new Vector3(0f, PostHeight - 0.1f, 0f), new Vector3(PostSpacing + 0.9f, 0.12f, 0.12f));
            for (int i = -1; i <= 1; i++) // le cylindre de Unity fait 2 m de haut : échelle Y = demi-hauteur
                Scenery($"Insulator_{i + 2}", PrimitiveType.Cylinder, metal, new Vector3(i * 0.35f, top + 0.14f, 0f), new Vector3(0.1f, 0.12f, 0.1f));
            // Câble arraché, pendu le long du poteau est.
            Scenery("Cable", PrimitiveType.Cylinder, metal, new Vector3(PostSpacing * 0.5f - 0.2f, 2.1f, 0.2f), new Vector3(0.03f, 0.95f, 0.03f))
                .localRotation = Quaternion.Euler(4f, 0f, -5f);

            Transform Scenery(string name, PrimitiveType type, Material material, Vector3 local, Vector3 scale)
            {
                Transform part = Part(name, root, type, material, local, scale);
                part.gameObject.isStatic = true;
                return part;
            }
        }

        /// <summary>Mort face contre terre, bassin en <paramref name="position"/> (au sol), sans collider ni Animator : la pose est enregistrée dans la scène.</summary>
        internal static bool BuildBody(string name, int layer, Vector3 position, float yaw)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(BodyModelPath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(BodyModelPath);
            AnimationClip die = AssetDatabase.LoadAllAssetsAtPath(AnimatorBuilder.ControllerPath).OfType<AnimationClip>()
                .FirstOrDefault(c => c.name == AnimatorBuilder.DieClip);
            if (model == null || avatar == null || die == null)
            {
                Debug.LogError(LogPrefix + $"corps : {BodyModelPath} (gen_stalker.py) ou clip {AnimatorBuilder.DieClip} (Build Animator) manquant.");
                return false;
            }
            var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
            body.name = name;
            if (!body.TryGetComponent(out Animator animator)) animator = body.AddComponent<Animator>();
            animator.avatar = avatar;
            die.SampleAnimation(body, die.length);
            Vector3 hips = animator.GetBoneTransform(HumanBodyBones.Hips).position - body.transform.position;
            Object.DestroyImmediate(animator);

            // Bassin à l'endroit voulu, point le plus bas au sol.
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            body.transform.SetPositionAndRotation(position - Vector3.ProjectOnPlane(turn * hips, Vector3.up), turn);
            float lowest = float.MaxValue;
            var baked = new Mesh();
            foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.BakeMesh(baked, true);
                foreach (Vector3 vertex in baked.vertices) lowest = Mathf.Min(lowest, skin.transform.TransformPoint(vertex).y);
            }
            Object.DestroyImmediate(baked);
            body.transform.position += Vector3.up * (position.y - lowest);
            foreach (Transform t in body.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            return true;
        }

        static void BuildRadio(int layer, Material metal, Material cloth, Material dial, Vector3 position)
        {
            var root = new GameObject("Radio_Marek") { layer = layer }.transform;
            root.SetPositionAndRotation(position, Quaternion.Euler(0f, RadioYaw, 0f));
            float middle = RadioSize.y * 0.5f, front = RadioSize.z * 0.5f;
            Part("Case", root, PrimitiveType.Cube, metal, Vector3.up * middle, RadioSize);
            Part("Speaker", root, PrimitiveType.Cube, cloth, new Vector3(0.06f, middle, front), new Vector3(0.11f, 0.14f, 0.008f));
            Part("Dial", root, PrimitiveType.Cube, dial, new Vector3(-0.06f, middle + 0.035f, front), new Vector3(0.09f, 0.05f, 0.01f));
            Part("Antenna", root, PrimitiveType.Cylinder, metal, new Vector3(-0.1f, RadioSize.y + 0.3f, -0.03f), new Vector3(0.008f, 0.3f, 0.008f));

            var glow = new GameObject("Glow").AddComponent<Light>();
            glow.transform.SetParent(root, false);
            glow.transform.localPosition = new Vector3(-0.06f, middle + 0.1f, front + 0.2f);
            glow.type = LightType.Point;
            glow.color = GlowColor;
            glow.intensity = GlowIntensity;
            glow.range = GlowRange;
            glow.shadows = LightShadows.None;

            var source = root.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1f;
            source.maxDistance = RadioRange;
            source.dopplerLevel = 0f;
            root.gameObject.AddComponent<RadioSignal>();
        }

        static Transform BuildZone(QuestData frequency, Vector3 position)
        {
            var zone = new GameObject("QuestZone_Signal") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            zone.transform.position = position + Vector3.up;
            var sphere = zone.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = ZoneRadius;
            zone.AddComponent<QuestTrigger>().Setup(frequency, QuestStepType.Reach, LastFrequencyBuilder.SignalTarget);
            return zone.transform;
        }

        static Transform Part(string name, Transform parent, PrimitiveType type, Material material, Vector3 position, Vector3 scale)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }
    }
}
