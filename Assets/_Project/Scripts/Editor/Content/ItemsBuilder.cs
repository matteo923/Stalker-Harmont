using System;
using System.Collections.Generic;
using Harmont.Items;
using UnityEditor;
using UnityEngine;

namespace Harmont.Editor
{
    /// <summary>
    /// Tools/Harmont/Build Items : crée ou met à jour les premiers objets (ItemData) dans ScriptableObjects/Items,
    /// leurs icônes générées par code (texture + sprite en sous-assets), et les inscrit dans ItemDatabase.
    /// Réexécutable : les assets existants gardent leur GUID.
    /// </summary>
    public static class ItemsBuilder
    {
        const string MenuPath = "Tools/Harmont/Build Items";
        const string ItemsFolder = "Assets/_Project/ScriptableObjects/Items";
        const string DatabasePath = ItemsFolder + "/ItemDatabase.asset";
        const string EffectsFolder = ItemsFolder + "/Effects";
        const int IconSize = 64;

        sealed class ItemSpec
        {
            public string File;
            public string Id;
            public string Name;
            public string Description;
            public float WeightKg;
            public int Size;
            public int MaxStack;
            public ItemCategory Category;
            public int SellValue;
            public Action<Color32[]> DrawIcon;
            public EffectSpec Effect;
            public ArtifactSpec Artifact;
            /// <summary>Notes contenues dans l'objet, créées ou mises à jour avec lui.</summary>
            public Func<NoteData[]> Notes;
        }

        /// <summary>Données d'artefact : l'objet est alors créé en ArtifactData.</summary>
        sealed class ArtifactSpec
        {
            public ArtifactOrigin Origin;
            public ArtifactRarity Rarity;
            public ArtifactWornEffect Worn;
            public Color Glow;
            public float GlowRange;
            public float GlowPulseHz;
            public ArtifactRepulse Repulse;
        }

        /// <summary>Effet d'utilisation (ItemEffect), créé dans Effects/ sous le nom Effect_&lt;id&gt;.</summary>
        sealed class EffectSpec
        {
            public float HealAmount;
            public float HealDuration;
            public bool CuresBurn;
        }

        static readonly ItemSpec[] Specs =
        {
            new ItemSpec
            {
                File = "Item_Medkit", Id = "medkit", Name = "Trousse de soin",
                Description = "Trousse militaire : pansements compressifs, antidouleur, hémostatique. Soigne une bonne partie des blessures.",
                WeightKg = 0.5f, Size = 1, MaxStack = 3, Category = ItemCategory.Soin, SellValue = 300,
                DrawIcon = DrawMedkit,
                Effect = new EffectSpec { HealAmount = 50f, HealDuration = 2f }
            },
            new ItemSpec
            {
                File = "Item_Bandage", Id = "bandage", Name = "Bandage",
                Description = "Rouleau de gaze. Arrête un saignement, soigne peu.",
                WeightKg = 0.1f, Size = 1, MaxStack = 5, Category = ItemCategory.Soin, SellValue = 60,
                DrawIcon = DrawBandage,
                Effect = new EffectSpec { HealAmount = 20f, CuresBurn = true }
            },
            new ItemSpec
            {
                File = "Item_PistolAmmo", Id = "ammo_9x18", Name = "Munitions de pistolet 9x18",
                Description = "Cartouches de pistolet 9x18 mm, courantes dans la Zone.",
                WeightKg = 0.01f, Size = 1, MaxStack = 50, Category = ItemCategory.Munition, SellValue = 2,
                DrawIcon = DrawPistolAmmo
            },
            new ItemSpec
            {
                File = "Item_ShotgunShells", Id = "ammo_12ga", Name = "Cartouches cal. 12",
                Description = "Cartouches de chevrotine calibre 12 pour fusil de chasse.",
                WeightKg = 0.05f, Size = 1, MaxStack = 20, Category = ItemCategory.Munition, SellValue = 5,
                DrawIcon = DrawShotgunShells
            },
            new ItemSpec
            {
                File = "Item_RifleAmmo", Id = "ammo_545x39", Name = "Munitions de fusil 5,45x39",
                Description = "Cartouches militaires 5,45x39 mm à douille d'acier laquée, pour fusil d'assaut.",
                WeightKg = 0.011f, Size = 1, MaxStack = 60, Category = ItemCategory.Munition, SellValue = 4,
                DrawIcon = DrawRifleAmmo
            },
            new ItemSpec
            {
                File = "Item_Scrap", Id = "scrap", Name = "Ferraille",
                Description = "Tôles, écrous et morceaux de tuyau. Lourd, mais un marchand en donne quelque chose.",
                WeightKg = 1.0f, Size = 2, MaxStack = 5, Category = ItemCategory.Divers, SellValue = 15,
                DrawIcon = DrawScrap
            },
            new ItemSpec
            {
                File = "Item_Conserve", Id = "canned_food", Name = "Conserve",
                Description = "Boîte de viande en gelée, étiquette arrachée, date illisible. Un repas entier pour qui n'a rien.",
                WeightKg = 0.4f, Size = 1, MaxStack = 5, Category = ItemCategory.Divers, SellValue = 40,
                DrawIcon = DrawConserve
            },
            new ItemSpec
            {
                File = "Item_Bolts", Id = "bolt_pack", Name = "Paquet de boulons",
                Description = "Poignée de boulons noués dans un chiffon. Utiliser le paquet les verse dans la sacoche, s'il y reste assez de place.",
                WeightKg = 0.25f, Size = 1, MaxStack = 6, Category = ItemCategory.Divers, SellValue = 10,
                DrawIcon = DrawBolts
            },
            new ItemSpec
            {
                File = "Item_KowalskiLog", Id = "kowalski_log", Name = "Carnet de Kowalski",
                Description = "Couverture de toile, pages gonflées d'humidité. Le même signe revient partout : un cercle ouvert, deux traits. Le Receleur l'attend.",
                WeightKg = 0.2f, Size = 1, MaxStack = 1, Category = ItemCategory.Quete, SellValue = 0,
                DrawIcon = DrawLog
            },
            new ItemSpec
            {
                File = "Item_MedicineBox", Id = "medicine_box", Name = "Boîte de médicaments",
                Description = "Antibiotiques sous plaquette, carton un peu écrasé, date encore bonne. De quoi faire tomber la fièvre d'un enfant.",
                WeightKg = 0.2f, Size = 1, MaxStack = 1, Category = ItemCategory.Quete, SellValue = 0,
                DrawIcon = DrawMedicineBox
            },
            new ItemSpec
            {
                File = "Item_PDA_Marek", Id = "pda_marek", Name = "PDA de Marek",
                Description = "Écran fêlé, batterie presque morte. Un prénom gravé au dos : Irina. Trois fichiers vocaux, le dernier coupé net.",
                WeightKg = 0.3f, Size = 1, MaxStack = 1, Category = ItemCategory.Quete, SellValue = 0,
                DrawIcon = DrawPda,
                Notes = LastFrequencyBuilder.SaveNotes
            },
            new ItemSpec
            {
                // Divers et non Quete : l'autre issue de Q04 la laisse au joueur, qui doit pouvoir s'en défaire.
                File = "Item_Rope", Id = "rope", Name = "Corde",
                Description = "Dix mètres de chanvre goudronné, un nœud à chaque bout. Assez solide pour tirer un homme.",
                WeightKg = 1.5f, Size = 1, MaxStack = 1, Category = ItemCategory.Divers, SellValue = 20,
                DrawIcon = DrawRope
            },
            new ItemSpec
            {
                // Deux moitiés, un seul objet : elles s'empilent (TornPhotoBuilder.Halves).
                File = "Item_TornPhoto", Id = "torn_photo", Name = "Moitié de photo",
                Description = "Photo déchirée en deux. Un homme d'un côté, une femme de l'autre, devant un immeuble. Leurs mains se tenaient à l'endroit de la déchirure.",
                WeightKg = 0.01f, Size = 1, MaxStack = TornPhotoBuilder.Halves, Category = ItemCategory.Quete, SellValue = 0,
                DrawIcon = DrawTornPhoto
            },
            new ItemSpec
            {
                File = "Item_RustyKey", Id = "rusty_key", Name = "Clé rouillée",
                Description = "Trouvée sur un pendu. La rouille a mangé l'anneau, mais les dents sont propres : elle servait encore.",
                WeightKg = 0.05f, Size = 1, MaxStack = 1, Category = ItemCategory.Quete, SellValue = 0,
                DrawIcon = DrawRustyKey
            },
            new ItemSpec
            {
                File = "Item_IlyaEnvelope", Id = "ilya_envelope", Name = "Enveloppe pour Ilya",
                Description = "Un prénom au crayon : Ilya. Dedans, une lettre et des billets pliés en quatre.",
                WeightKg = 0.05f, Size = 1, MaxStack = 1, Category = ItemCategory.Quete, SellValue = 0,
                DrawIcon = DrawEnvelope,
                Notes = HangedStashBuilder.SaveLetter
            },
            new ItemSpec
            {
                File = "Artifact_Goutte", Id = "art_goutte", Name = "Goutte",
                Description = "Larme de métal sombre arrachée à une anomalie gravitationnelle. Étrangement lourde ; portée contre soi, elle allège pourtant le reste du chargement.",
                WeightKg = 3.0f, Size = 1, MaxStack = 1, Category = ItemCategory.Artefact, SellValue = 2500,
                DrawIcon = DrawGoutte,
                Artifact = new ArtifactSpec
                {
                    Origin = ArtifactOrigin.Gravite, Rarity = ArtifactRarity.Commun,
                    Worn = new ArtifactWornEffect
                    {
                        carryWeightBonusKg = 5f, staminaRegenMultiplier = 0.9f,
                        flashlightDrainMultiplier = 1f, footstepNoiseMultiplier = 1f, moveSpeedMultiplier = 1f
                    },
                    Glow = new Color(0.35f, 0.45f, 1.6f), GlowRange = 1.2f, GlowPulseHz = 0.3f
                }
            },
            new ItemSpec
            {
                File = "Artifact_Braise", Id = "art_braise", Name = "Braise",
                Description = "Concrétion translucide née dans la gelée. Toujours tiède au toucher, elle referme lentement les plaies mais vide la lampe deux fois plus vite.",
                WeightKg = 2.5f, Size = 1, MaxStack = 1, Category = ItemCategory.Artefact, SellValue = 4000,
                DrawIcon = DrawBraise,
                Artifact = new ArtifactSpec
                {
                    Origin = ArtifactOrigin.Gelee, Rarity = ArtifactRarity.Rare,
                    Worn = new ArtifactWornEffect
                    {
                        burnResistance = 0.5f, healthPerSecond = 0.5f, staminaRegenMultiplier = 1f,
                        flashlightDrainMultiplier = 2f, footstepNoiseMultiplier = 1f, moveSpeedMultiplier = 1f
                    },
                    Glow = new Color(1.8f, 0.6f, 0.15f), GlowRange = 1.8f, GlowPulseHz = 0.8f
                }
            },
            new ItemSpec
            {
                File = "Artifact_Noeud", Id = "art_noeud", Name = "Noeud",
                Description = "Pelote de fils argentés tressés par les cheveux d'ange. Encombrante et pesante, elle étouffe le bruit des pas mais ralentit la marche.",
                WeightKg = 4.0f, Size = 2, MaxStack = 1, Category = ItemCategory.Artefact, SellValue = 6000,
                DrawIcon = DrawNoeud,
                Artifact = new ArtifactSpec
                {
                    Origin = ArtifactOrigin.CheveuxDAnge, Rarity = ArtifactRarity.Rare,
                    Worn = new ArtifactWornEffect
                    {
                        impactResistance = 0.2f, staminaRegenMultiplier = 1.25f,
                        flashlightDrainMultiplier = 1f, footstepNoiseMultiplier = 0.5f, moveSpeedMultiplier = 0.9f
                    },
                    Glow = new Color(1.3f, 1.4f, 1.6f), GlowRange = 1.5f, GlowPulseHz = 0.5f
                }
            },
            new ItemSpec
            {
                File = "Artifact_Eclat", Id = "art_eclat", Name = "Éclat",
                Description = "Esquille cristalline crépitant de fils lumineux. Serrée dans le poing, elle libère un flash aveuglant et une onde qui repousse ce qui rôde autour. Trois décharges, pas une de plus.",
                WeightKg = 1.0f, Size = 1, MaxStack = 1, Category = ItemCategory.Artefact, SellValue = 3500,
                DrawIcon = DrawEclat,
                Artifact = new ArtifactSpec
                {
                    Origin = ArtifactOrigin.CheveuxDAnge, Rarity = ArtifactRarity.Rare,
                    Worn = ArtifactWornEffect.Neutral,
                    Glow = new Color(1.2f, 1.5f, 1.9f), GlowRange = 1.4f, GlowPulseHz = 1.2f,
                    Repulse = new ArtifactRepulse
                    {
                        charges = 3, radius = 5f, force = 12f, duration = 3f,
                        flashIntensity = 40f, flashDuration = 0.35f
                    }
                }
            },
        };

        [MenuItem(MenuPath)]
        public static void Run()
        {
            EnsureFolder(ItemsFolder);

            var items = new List<ItemData>(Specs.Length);
            foreach (var spec in Specs) items.Add(BuildItem(spec));

            var database = AssetDatabase.LoadAssetAtPath<ItemDatabase>(DatabasePath);
            if (database == null)
            {
                database = ScriptableObject.CreateInstance<ItemDatabase>();
                AssetDatabase.CreateAsset(database, DatabasePath);
            }
            int added = Register(database, items);

            AssetDatabase.SaveAssets();
            var duplicates = database.FindDuplicateIds();
            if (duplicates.Count > 0)
                Debug.LogError($"[Harmont] Build Items : ids en double dans {DatabasePath} : {string.Join(", ", duplicates)}.");
            Debug.Log($"[Harmont] Build Items : {items.Count} objets à jour, {added} ajoutés à {DatabasePath} ({database.Count} au total).");
        }

        static ItemData BuildItem(ItemSpec spec)
        {
            string path = $"{ItemsFolder}/{spec.File}.asset";
            var item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            bool wantsArtifact = spec.Artifact != null;
            if (item != null && (item is ArtifactData) != wantsArtifact)
            {
                Debug.LogError($"[Harmont] Build Items : {path} n'a pas le bon type ({item.GetType().Name}) ; supprimez-le puis relancez.");
                return item;
            }
            if (item == null)
            {
                item = wantsArtifact ? ScriptableObject.CreateInstance<ArtifactData>() : ScriptableObject.CreateInstance<ItemData>();
                AssetDatabase.CreateAsset(item, path);
            }

            Sprite icon = BuildIcon(path, spec);

            var so = new SerializedObject(item);
            so.FindProperty("id").stringValue = spec.Id;
            so.FindProperty("displayName").stringValue = spec.Name;
            so.FindProperty("description").stringValue = spec.Description;
            so.FindProperty("icon").objectReferenceValue = icon;
            so.FindProperty("weightKg").floatValue = spec.WeightKg;
            so.FindProperty("size").intValue = spec.Size;
            so.FindProperty("maxStack").intValue = spec.MaxStack;
            so.FindProperty("category").enumValueIndex = (int)spec.Category;
            so.FindProperty("sellValue").intValue = spec.SellValue;
            so.FindProperty("effect").objectReferenceValue = BuildEffect(spec);
            NoteData[] notes = spec.Notes?.Invoke() ?? Array.Empty<NoteData>();
            var list = so.FindProperty("notes");
            list.arraySize = notes.Length;
            for (int i = 0; i < notes.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = notes[i];
            if (wantsArtifact) WriteArtifact(so, spec.Artifact);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(item);
            return item;
        }

        static void WriteArtifact(SerializedObject so, ArtifactSpec a)
        {
            so.FindProperty("origin").enumValueIndex = (int)a.Origin;
            so.FindProperty("rarity").enumValueIndex = (int)a.Rarity;
            var worn = so.FindProperty("wornEffect");
            worn.FindPropertyRelative("carryWeightBonusKg").floatValue = a.Worn.carryWeightBonusKg;
            worn.FindPropertyRelative("healthPerSecond").floatValue = a.Worn.healthPerSecond;
            worn.FindPropertyRelative("staminaRegenMultiplier").floatValue = a.Worn.staminaRegenMultiplier;
            worn.FindPropertyRelative("burnResistance").floatValue = a.Worn.burnResistance;
            worn.FindPropertyRelative("impactResistance").floatValue = a.Worn.impactResistance;
            worn.FindPropertyRelative("flashlightDrainMultiplier").floatValue = a.Worn.flashlightDrainMultiplier;
            worn.FindPropertyRelative("footstepNoiseMultiplier").floatValue = a.Worn.footstepNoiseMultiplier;
            worn.FindPropertyRelative("moveSpeedMultiplier").floatValue = a.Worn.moveSpeedMultiplier;
            so.FindProperty("glowColor").colorValue = a.Glow;
            so.FindProperty("glowRange").floatValue = a.GlowRange;
            so.FindProperty("glowPulseHz").floatValue = a.GlowPulseHz;
            var repulse = so.FindProperty("repulse");
            repulse.FindPropertyRelative("charges").intValue = a.Repulse.charges;
            repulse.FindPropertyRelative("radius").floatValue = a.Repulse.radius;
            repulse.FindPropertyRelative("force").floatValue = a.Repulse.force;
            repulse.FindPropertyRelative("duration").floatValue = a.Repulse.duration;
            repulse.FindPropertyRelative("flashIntensity").floatValue = a.Repulse.flashIntensity;
            repulse.FindPropertyRelative("flashDuration").floatValue = a.Repulse.flashDuration;
        }

        /// <summary>ItemEffect de l'objet, créé ou mis à jour ; null si l'objet n'en a pas.</summary>
        static ItemEffect BuildEffect(ItemSpec spec)
        {
            if (spec.Effect == null) return null;
            EnsureFolder(EffectsFolder);
            string path = $"{EffectsFolder}/Effect_{spec.Id}.asset";
            var effect = AssetDatabase.LoadAssetAtPath<ItemEffect>(path);
            if (effect == null)
            {
                effect = ScriptableObject.CreateInstance<ItemEffect>();
                AssetDatabase.CreateAsset(effect, path);
            }

            var so = new SerializedObject(effect);
            so.FindProperty("healAmount").floatValue = spec.Effect.HealAmount;
            so.FindProperty("healDuration").floatValue = spec.Effect.HealDuration;
            so.FindProperty("curesBurn").boolValue = spec.Effect.CuresBurn;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(effect);
            return effect;
        }

        /// <summary>Texture et sprite de l'icône en sous-assets de l'objet ; la texture garde son identité, le sprite est recréé.</summary>
        static Sprite BuildIcon(string assetPath, ItemSpec spec)
        {
            Texture2D texture = null;
            foreach (var sub in AssetDatabase.LoadAllAssetRepresentationsAtPath(assetPath))
            {
                if (sub is Texture2D t && texture == null) texture = t;
                else if (sub is Sprite || sub is Texture2D)
                {
                    AssetDatabase.RemoveObjectFromAsset(sub);
                    UnityEngine.Object.DestroyImmediate(sub, true);
                }
            }

            if (texture == null)
            {
                texture = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, false);
                AssetDatabase.AddObjectToAsset(texture, assetPath);
            }
            else if (texture.width != IconSize || texture.height != IconSize)
            {
                texture.Reinitialize(IconSize, IconSize, TextureFormat.RGBA32, false);
            }

            texture.name = $"T_Icon_{spec.Id}";
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            var pixels = new Color32[IconSize * IconSize];
            spec.DrawIcon(pixels);
            AddOutline(pixels, new Color32(18, 16, 14, 255));
            texture.SetPixels32(pixels);
            texture.Apply(false, false);

            var sprite = Sprite.Create(texture, new Rect(0, 0, IconSize, IconSize), new Vector2(0.5f, 0.5f), IconSize);
            sprite.name = $"Icon_{spec.Id}";
            AssetDatabase.AddObjectToAsset(sprite, assetPath);
            return sprite;
        }

        /// <summary>Ajoute les objets absents (par id) à la base ; renvoie le nombre d'ajouts.</summary>
        static int Register(ItemDatabase database, List<ItemData> items)
        {
            var so = new SerializedObject(database);
            var list = so.FindProperty("items");
            int added = 0;
            foreach (var item in items)
            {
                bool present = false;
                for (int i = 0; i < list.arraySize; i++)
                {
                    var existing = list.GetArrayElementAtIndex(i).objectReferenceValue as ItemData;
                    if (existing == item || (existing != null && existing.Id == item.Id)) { present = true; break; }
                }
                if (present) continue;
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = item;
                added++;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            database.Rebuild();
            EditorUtility.SetDirty(database);
            return added;
        }

        // ---------- Icônes (64 × 64, origine en bas à gauche, fond transparent) ----------

        static void DrawMedkit(Color32[] p)
        {
            var body = new Color32(150, 34, 30, 255);
            var shade = new Color32(105, 22, 20, 255);
            var light = new Color32(196, 70, 60, 255);
            var cross = new Color32(232, 228, 214, 255);
            var metal = new Color32(120, 118, 110, 255);

            FillRect(p, 22, 46, 42, 52, metal);       // poignée
            FillRect(p, 26, 46, 38, 49, Clear);
            FillRect(p, 8, 10, 56, 46, body);
            FillRect(p, 8, 10, 56, 14, shade);
            FillRect(p, 8, 42, 56, 46, light);
            FillRect(p, 8, 40, 56, 41, shade);        // couvercle
            FillRect(p, 27, 16, 37, 38, cross);
            FillRect(p, 21, 22, 43, 32, cross);
        }

        static void DrawBandage(Color32[] p)
        {
            var gauze = new Color32(226, 218, 196, 255);
            var shade = new Color32(184, 174, 150, 255);
            var core = new Color32(140, 128, 104, 255);

            FillRect(p, 30, 10, 58, 22, gauze);       // bande déroulée
            for (int x = 34; x < 58; x += 6) FillRect(p, x, 10, x + 1, 22, shade);
            FillCircle(p, 26, 34, 20, gauze);
            Ring(p, 26, 34, 15, 16, shade);
            Ring(p, 26, 34, 10, 11, shade);
            FillCircle(p, 26, 34, 6, core);
            FillCircle(p, 26, 34, 3, Clear);
        }

        static void DrawPistolAmmo(Color32[] p)
        {
            var brass = new Color32(196, 156, 64, 255);
            var brassDark = new Color32(146, 110, 40, 255);
            var copper = new Color32(178, 98, 58, 255);
            var copperLight = new Color32(214, 134, 88, 255);

            for (int i = 0; i < 3; i++)
            {
                int x = 12 + i * 15;
                FillRect(p, x, 10, x + 10, 34, brass);         // douille
                FillRect(p, x, 10, x + 10, 13, brassDark);      // culot
                FillRect(p, x + 7, 14, x + 10, 34, brassDark);
                FillRect(p, x + 1, 34, x + 9, 42, copper);      // ogive
                FillRect(p, x + 2, 42, x + 8, 46, copper);
                FillRect(p, x + 3, 46, x + 7, 48, copper);
                FillRect(p, x + 2, 35, x + 4, 45, copperLight);
            }
        }

        static void DrawShotgunShells(Color32[] p)
        {
            var hull = new Color32(170, 36, 32, 255);
            var hullDark = new Color32(118, 24, 22, 255);
            var brass = new Color32(196, 156, 64, 255);
            var brassDark = new Color32(146, 110, 40, 255);
            var crimp = new Color32(136, 28, 26, 255);

            for (int i = 0; i < 2; i++)
            {
                int x = 14 + i * 22;
                int y = 8 + i * 4;
                FillRect(p, x - 1, y, x + 15, y + 3, brassDark); // bourrelet
                FillRect(p, x, y + 3, x + 14, y + 14, brass);    // culot laiton
                FillRect(p, x + 10, y + 3, x + 14, y + 14, brassDark);
                FillRect(p, x, y + 14, x + 14, y + 48, hull);    // tube plastique
                FillRect(p, x + 10, y + 14, x + 14, y + 48, hullDark);
                FillRect(p, x + 2, y + 46, x + 12, y + 50, crimp); // sertissage
                FillRect(p, x + 2, y + 16, x + 4, y + 44, new Color32(206, 72, 64, 255));
            }
        }

        static void DrawRifleAmmo(Color32[] p)
        {
            var lacquer = new Color32(112, 96, 52, 255);      // douille d'acier laquée
            var lacquerDark = new Color32(78, 66, 34, 255);
            var jacket = new Color32(150, 130, 78, 255);      // ogive chemisée
            var jacketLight = new Color32(190, 170, 110, 255);

            for (int i = 0; i < 3; i++)
            {
                int x = 14 + i * 13;
                FillRect(p, x, 6, x + 9, 9, lacquerDark);         // culot
                FillRect(p, x, 9, x + 9, 36, lacquer);            // corps
                FillRect(p, x + 6, 9, x + 9, 36, lacquerDark);
                FillRect(p, x + 1, 36, x + 8, 39, lacquer);       // épaule
                FillRect(p, x + 2, 39, x + 7, 44, lacquer);       // collet
                FillRect(p, x + 2, 44, x + 7, 52, jacket);        // ogive longue
                FillRect(p, x + 3, 52, x + 6, 57, jacket);
                FillRect(p, x + 3, 45, x + 4, 55, jacketLight);
            }
        }

        static void DrawScrap(Color32[] p)
        {
            var steel = new Color32(128, 130, 128, 255);
            var steelDark = new Color32(86, 88, 88, 255);
            var rust = new Color32(140, 74, 38, 255);
            var rustLight = new Color32(176, 102, 54, 255);

            // Tôle tordue.
            for (int y = 12; y < 36; y++)
            {
                int left = 6 + (y - 12) / 3;
                int right = 44 - (y - 12) / 5;
                FillRect(p, left, y, right, y + 1, steel);
            }
            FillRect(p, 14, 14, 22, 20, rust);
            FillRect(p, 30, 26, 36, 32, rustLight);
            FillRect(p, 8, 12, 42, 14, steelDark);

            // Bout de tuyau.
            FillRect(p, 30, 36, 58, 46, rust);
            FillRect(p, 30, 36, 58, 38, new Color32(104, 54, 28, 255));
            FillRect(p, 30, 44, 58, 46, rustLight);
            FillCircle(p, 57, 41, 5, rust);
            FillCircle(p, 57, 41, 2, new Color32(40, 22, 14, 255));

            // Écrou hexagonal.
            FillCircle(p, 18, 46, 9, steelDark);
            FillRect(p, 9, 44, 27, 48, steelDark);
            FillCircle(p, 18, 46, 4, Clear);
            Ring(p, 18, 46, 7, 7, steel);
        }

        static void DrawBolts(Color32[] p)
        {
            var steel = new Color32(150, 152, 150, 255);
            var steelDark = new Color32(90, 92, 94, 255);
            var rust = new Color32(140, 74, 38, 255);

            // Trois boulons debout : tige filetée, puis tête.
            foreach (var (x, y) in new[] { (8, 16), (25, 10), (42, 18) })
            {
                FillRect(p, x + 4, y, x + 10, y + 28, steel);
                for (int thread = y + 2; thread < y + 22; thread += 4) FillRect(p, x + 4, thread, x + 10, thread + 1, steelDark);
                FillRect(p, x, y + 28, x + 14, y + 37, steel);
                FillRect(p, x, y + 28, x + 4, y + 37, steelDark);
                FillRect(p, x + 9, y + 30, x + 13, y + 33, rust);
            }
        }

        static void DrawLog(Color32[] p)
        {
            var cover = new Color32(104, 98, 62, 255);
            var coverDark = new Color32(70, 65, 40, 255);
            var paper = new Color32(204, 188, 146, 255);
            var ink = new Color32(38, 34, 30, 255);

            FillRect(p, 16, 8, 52, 12, paper);        // tranche des pages
            FillRect(p, 48, 8, 52, 54, paper);
            FillRect(p, 12, 12, 48, 58, cover);
            FillRect(p, 12, 12, 18, 58, coverDark);   // dos
            Ring(p, 33, 36, 8, 9, ink);               // signe : cercle ouvert en haut, deux traits
            FillRect(p, 29, 43, 38, 47, cover);
            FillRect(p, 30, 23, 32, 50, ink);
            FillRect(p, 35, 23, 37, 50, ink);
        }

        static void DrawMedicineBox(Color32[] p)
        {
            var card = new Color32(222, 220, 208, 255);
            var cardDark = new Color32(168, 166, 154, 255);
            var stripe = new Color32(58, 122, 112, 255);
            var cross = new Color32(176, 44, 38, 255);
            var foil = new Color32(176, 180, 184, 255);
            var pill = new Color32(238, 236, 226, 255);

            FillRect(p, 14, 40, 46, 58, foil);        // plaquette qui dépasse
            for (int x = 20; x <= 40; x += 10) FillCircle(p, x, 52, 3, pill);
            FillRect(p, 8, 8, 56, 44, card);          // carton
            FillRect(p, 50, 8, 56, 44, cardDark);
            FillRect(p, 8, 8, 56, 14, stripe);
            FillRect(p, 17, 20, 23, 38, cross);
            FillRect(p, 11, 26, 29, 32, cross);
            FillRect(p, 33, 31, 47, 33, cardDark);    // texte illisible
            FillRect(p, 33, 25, 44, 27, cardDark);
        }

        static void DrawPda(Color32[] p)
        {
            var shell = new Color32(74, 78, 70, 255);
            var shellDark = new Color32(48, 51, 46, 255);
            var screen = new Color32(34, 58, 44, 255);
            var wave = new Color32(126, 206, 120, 255);
            var crack = new Color32(196, 204, 192, 255);
            var button = new Color32(168, 70, 48, 255);

            FillRect(p, 42, 54, 46, 62, shellDark);   // antenne
            FillRect(p, 14, 6, 50, 56, shell);
            FillRect(p, 46, 6, 50, 56, shellDark);
            FillRect(p, 18, 24, 44, 52, screen);
            int[] bars = { 2, 5, 9, 4, 7, 2, 1, 1 };  // onde sonore, coupée net
            for (int i = 0; i < bars.Length; i++) FillRect(p, 20 + i * 3, 37 - bars[i], 21 + i * 3, 38 + bars[i], wave);
            for (int i = 0; i < 12; i++) FillRect(p, 31 + i, 51 - i, 33 + i, 52 - i, crack);
            FillCircle(p, 31, 15, 4, button);
            FillRect(p, 19, 13, 24, 17, shellDark);
            FillRect(p, 38, 13, 43, 17, shellDark);
        }

        static void DrawRope(Color32[] p)
        {
            var hemp = new Color32(178, 142, 88, 255);
            var hempDark = new Color32(118, 90, 52, 255);
            var hempLight = new Color32(214, 182, 126, 255);

            Ring(p, 32, 34, 12, 25, hemp);            // rouleau : trois tours
            Ring(p, 32, 34, 16, 16, hempDark);
            Ring(p, 32, 34, 21, 21, hempDark);
            Ring(p, 32, 34, 24, 24, hempLight);
            FillRect(p, 27, 6, 37, 26, hemp);         // tours serrés autour du rouleau
            for (int y = 9; y < 26; y += 5) FillRect(p, 27, y, 37, y + 1, hempDark);
            FillRect(p, 40, 4, 45, 16, hemp);         // bout libre, noué
            FillCircle(p, 42, 7, 4, hempLight);
        }

        static void DrawTornPhoto(Color32[] p)
        {
            var paper = new Color32(222, 214, 190, 255);
            var sky = new Color32(150, 142, 118, 255);
            var wall = new Color32(104, 96, 80, 255);
            var figure = new Color32(52, 46, 40, 255);
            var skin = new Color32(196, 176, 140, 255);

            FillRect(p, 14, 8, 50, 56, paper);        // tirage et sa marge blanche
            FillRect(p, 18, 14, 50, 52, sky);
            FillRect(p, 18, 14, 50, 40, wall);        // immeuble
            FillRect(p, 24, 14, 36, 34, figure);      // silhouette
            FillCircle(p, 30, 38, 4, skin);
            FillRect(p, 36, 24, 50, 27, figure);      // bras tendu, coupé par la déchirure
            for (int y = 8; y < 56; y++)              // bord déchiré en dents, liseré de papier
            {
                int edge = 42 + Mathf.Abs(y % 10 - 5);
                FillRect(p, edge - 2, y, edge, y + 1, paper);
                FillRect(p, edge, y, 50, y + 1, Clear);
            }
        }

        static void DrawRustyKey(Color32[] p)
        {
            var rust = new Color32(140, 78, 42, 255);
            var rustDark = new Color32(92, 50, 30, 255);
            var rustLight = new Color32(186, 116, 66, 255);
            var steel = new Color32(156, 154, 146, 255);

            Ring(p, 32, 48, 6, 11, rust);             // anneau
            Ring(p, 32, 48, 6, 7, rustDark);
            FillCircle(p, 25, 55, 2, rustLight);
            FillRect(p, 29, 8, 35, 38, rust);         // tige
            FillRect(p, 33, 8, 35, 38, rustDark);
            FillRect(p, 27, 34, 37, 37, rustLight);
            FillRect(p, 35, 8, 46, 13, steel);        // dents, propres
            FillRect(p, 35, 17, 43, 21, steel);
        }

        static void DrawEnvelope(Color32[] p)
        {
            var paper = new Color32(206, 190, 150, 255);
            var fold = new Color32(150, 134, 98, 255);
            var note = new Color32(104, 128, 92, 255);
            var noteDark = new Color32(70, 90, 64, 255);
            var ink = new Color32(48, 44, 42, 255);

            FillRect(p, 16, 40, 48, 54, note);        // billets qui dépassent
            FillRect(p, 16, 50, 48, 51, noteDark);
            FillRect(p, 8, 12, 56, 46, paper);
            for (int i = 0; i < 24; i++)              // rabat
            {
                FillRect(p, 8 + i, 44 - i * 2 / 3, 10 + i, 46 - i * 2 / 3, fold);
                FillRect(p, 54 - i, 44 - i * 2 / 3, 56 - i, 46 - i * 2 / 3, fold);
            }
            FillRect(p, 22, 18, 24, 25, ink);         // prénom au crayon
            FillRect(p, 27, 18, 29, 25, ink);
            FillRect(p, 32, 18, 34, 22, ink);
            FillRect(p, 37, 18, 42, 22, ink);
        }

        static void DrawConserve(Color32[] p)
        {
            var tin = new Color32(150, 152, 148, 255);
            var tinDark = new Color32(98, 100, 98, 255);
            var tinLight = new Color32(200, 202, 196, 255);
            var label = new Color32(122, 104, 58, 255);
            var labelDark = new Color32(84, 70, 38, 255);

            FillRect(p, 14, 10, 50, 52, tin);         // boîte
            FillRect(p, 42, 10, 50, 52, tinDark);
            FillRect(p, 18, 10, 21, 52, tinLight);
            FillRect(p, 14, 18, 50, 42, label);       // étiquette déchirée
            FillRect(p, 42, 18, 50, 42, labelDark);
            FillRect(p, 30, 34, 38, 42, tin);
            FillRect(p, 12, 8, 52, 12, tinDark);      // rebords sertis
            FillRect(p, 12, 50, 52, 54, tinLight);
            FillRect(p, 26, 54, 38, 57, tinDark);     // languette
        }

        static void DrawGoutte(Color32[] p)
        {
            var dark = new Color32(34, 40, 78, 255);
            var mid = new Color32(62, 78, 150, 255);
            var light = new Color32(150, 170, 240, 255);
            var halo = new Color32(90, 110, 220, 90);

            Ring(p, 32, 26, 18, 20, halo);
            FillCircle(p, 32, 24, 15, dark);
            for (int y = 24; y < 56; y++)                     // pointe de la goutte
            {
                int half = Mathf.RoundToInt(15f * (1f - (y - 24) / 32f));
                FillRect(p, 32 - half, y, 32 + half + 1, y + 1, dark);
            }
            FillCircle(p, 30, 26, 10, mid);
            FillCircle(p, 26, 30, 3, light);
            FillRect(p, 25, 35, 27, 40, light);
        }

        static void DrawBraise(Color32[] p)
        {
            var crust = new Color32(110, 40, 16, 255);
            var ember = new Color32(220, 96, 24, 255);
            var hot = new Color32(255, 196, 90, 255);
            var halo = new Color32(255, 120, 40, 90);

            Ring(p, 32, 32, 22, 24, halo);
            FillCircle(p, 32, 32, 19, crust);
            FillCircle(p, 34, 30, 14, ember);
            FillCircle(p, 36, 28, 7, hot);
            FillRect(p, 18, 38, 30, 41, crust);               // fissures
            FillRect(p, 40, 40, 46, 43, crust);
            FillRect(p, 22, 20, 26, 26, crust);
        }

        static void DrawNoeud(Color32[] p)
        {
            var silver = new Color32(196, 204, 214, 255);
            var shade = new Color32(120, 128, 144, 255);
            var core = new Color32(232, 238, 250, 255);
            var halo = new Color32(200, 210, 255, 80);

            Ring(p, 32, 32, 24, 26, halo);
            Ring(p, 32, 32, 18, 21, silver);
            Ring(p, 22, 38, 8, 10, shade);
            Ring(p, 42, 38, 8, 10, shade);
            Ring(p, 32, 22, 8, 10, silver);
            FillCircle(p, 32, 33, 7, core);
            for (int i = -12; i <= 12; i++) FillRect(p, 32 + i, 33 + i / 2, 33 + i, 35 + i / 2, shade);
        }

        static void DrawEclat(Color32[] p)
        {
            var crystal = new Color32(150, 190, 240, 255);
            var shade = new Color32(80, 110, 170, 255);
            var core = new Color32(240, 248, 255, 255);
            var halo = new Color32(170, 210, 255, 90);

            Ring(p, 32, 32, 22, 24, halo);
            for (int y = 10; y < 56; y++)                     // esquille en losange
            {
                int half = Mathf.RoundToInt(10f * (1f - Mathf.Abs(y - 33) / 23f));
                FillRect(p, 32 - half, y, 32 + half + 1, y + 1, crystal);
                FillRect(p, 32, y, 32 + half + 1, y + 1, shade);
            }
            FillRect(p, 30, 22, 33, 44, core);
            for (int i = 0; i < 6; i++)                       // arcs électriques
            {
                FillRect(p, 12 + i * 2, 40 - i * 3, 15 + i * 2, 42 - i * 3, core);
                FillRect(p, 50 - i * 2, 24 + i * 3, 53 - i * 2, 26 + i * 3, core);
            }
        }

        // ---------- Primitives de dessin ----------

        static readonly Color32 Clear = new Color32(0, 0, 0, 0);

        /// <summary>Remplit [xMin, xMax[ × [yMin, yMax[.</summary>
        static void FillRect(Color32[] p, int xMin, int yMin, int xMax, int yMax, Color32 c)
        {
            for (int y = Mathf.Max(0, yMin); y < Mathf.Min(IconSize, yMax); y++)
            for (int x = Mathf.Max(0, xMin); x < Mathf.Min(IconSize, xMax); x++)
                p[y * IconSize + x] = c;
        }

        static void FillCircle(Color32[] p, int cx, int cy, int r, Color32 c) => Ring(p, cx, cy, 0, r, c);

        /// <summary>Anneau entre les rayons rMin et rMax (bornes comprises).</summary>
        static void Ring(Color32[] p, int cx, int cy, int rMin, int rMax, Color32 c)
        {
            float inner = (rMin - 0.5f) * (rMin - 0.5f);
            float outer = (rMax + 0.5f) * (rMax + 0.5f);
            for (int y = cy - rMax; y <= cy + rMax; y++)
            for (int x = cx - rMax; x <= cx + rMax; x++)
            {
                if (x < 0 || y < 0 || x >= IconSize || y >= IconSize) continue;
                float d = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                if (d <= outer && (rMin <= 0 || d >= inner)) p[y * IconSize + x] = c;
            }
        }

        /// <summary>Contour d'un pixel autour des formes, pour la lisibilité sur le fond de l'inventaire.</summary>
        static void AddOutline(Color32[] p, Color32 c)
        {
            var source = (Color32[])p.Clone();
            for (int y = 0; y < IconSize; y++)
            for (int x = 0; x < IconSize; x++)
            {
                if (source[y * IconSize + x].a != 0) continue;
                bool edge = false;
                for (int dy = -1; dy <= 1 && !edge; dy++)
                for (int dx = -1; dx <= 1 && !edge; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= IconSize || ny >= IconSize) continue;
                    edge = source[ny * IconSize + nx].a != 0;
                }
                if (edge) p[y * IconSize + x] = c;
            }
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
