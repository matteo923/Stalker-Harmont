using System;
using System.Collections.Generic;
using Harmont.Core;
using Harmont.Player;
using Harmont.Save;
using Harmont.UI;
using UnityEngine;

namespace Harmont.Items
{
    /// <summary>
    /// Artefacts répulsifs (sur le joueur, <see cref="IItemUseHandler"/>) : « Utiliser » un <see cref="ArtifactData"/>
    /// dont <see cref="ArtifactData.Repulse"/> a des charges émet un flash (lumière ponctuelle à la couleur de la lueur,
    /// qui s'éteint en <see cref="ArtifactRepulse.flashDuration"/> s) et une décharge : chaque <see cref="IRepellable"/>
    /// dans le rayon reçoit <see cref="IRepellable.RepelByArtifact"/> une fois, puis une charge est retirée. Sans charge,
    /// l'artefact reste dans l'inventaire (vendable) mais ne s'utilise plus. Les charges sont suivies par artefact.
    /// L'action UseArtifact (X ; LB) décharge l'artefact porté (<see cref="ArtifactEquip"/>).
    /// </summary>
    public sealed class ArtifactRepulsor : MonoBehaviour, IItemUseHandler, ISaveable
    {
        [SerializeField, Tooltip("Hauteur du centre de la décharge et du flash au-dessus du pivot, en m.")]
        float originHeight = 1.2f;
        [SerializeField, Tooltip("Inventaire d'où vient l'artefact ; à défaut, celui de cet objet (ajouté par la scène).")]
        InventoryManager inventory;
        [SerializeField, Tooltip("Entrées du joueur (action UseArtifact) ; à défaut, celles de cet objet.")]
        PlayerInputReader input;
        [SerializeField, Tooltip("Artefact porté que UseArtifact décharge ; à défaut, celui de cet objet.")]
        ArtifactEquip equip;

        readonly Dictionary<ArtifactData, int> _used = new();
        readonly HashSet<IRepellable> _hit = new();
        Light _flash;
        float _flashTime;
        float _flashDuration;
        float _flashPeak;
        PlayerHealth _health;

        /// <summary>Décharge émise : artefact, nombre de cibles repoussées.</summary>
        public event Action<ArtifactData, int> Discharged;

        /// <summary>Lumière du flash (créée au réveil, éteinte au repos).</summary>
        public Light Flash => _flash;

        /// <summary>Vrai tant que le flash de la dernière décharge brille.</summary>
        public bool IsFlashing => _flash != null && _flash.enabled;

        InventoryManager Inventory => inventory != null ? inventory : inventory = GetComponent<InventoryManager>();

        ArtifactEquip Equip => equip != null ? equip : equip = GetComponent<ArtifactEquip>();

        /// <summary>Artefact porté s'il est répulsif, sinon null.</summary>
        public ArtifactData WornRepulsor => Equip != null && Equip.Worn != null && Equip.Worn.Repulse.IsRepulsor ? Equip.Worn : null;

        Vector3 Origin => transform.position + Vector3.up * originHeight;

        void Awake()
        {
            _health = GetComponent<PlayerHealth>();
            var go = new GameObject("RepulsorFlash");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * originHeight;
            _flash = go.AddComponent<Light>();
            _flash.type = LightType.Point;
            _flash.shadows = LightShadows.None;
            _flash.intensity = 0f;
            _flash.enabled = false;
        }

        /// <summary>Charges restantes de <paramref name="artifact"/> (0 s'il n'est pas répulsif).</summary>
        public int ChargesLeft(ArtifactData artifact)
        {
            if (artifact == null || !artifact.Repulse.IsRepulsor) return 0;
            _used.TryGetValue(artifact, out int used);
            return Mathf.Max(0, artifact.Repulse.charges - used);
        }

        /// <summary>Levé quand les charges sont rétablies par <see cref="RestoreCharges"/>.</summary>
        public event Action ChargesRestored;

        /// <summary>Copie des charges dépensées par artefact (point de contrôle).</summary>
        public Dictionary<ArtifactData, int> CaptureCharges() => new(_used);

        /// <summary>Rétablit les charges dépensées enregistrées par <see cref="CaptureCharges"/> (null = toutes pleines).</summary>
        public void RestoreCharges(IReadOnlyDictionary<ArtifactData, int> used)
        {
            _used.Clear();
            if (used != null)
                foreach (var pair in used)
                    if (pair.Key != null && pair.Value > 0) _used[pair.Key] = pair.Value;
            ChargesRestored?.Invoke();
        }

        void ISaveable.SaveTo(SaveData data)
        {
            var charges = new List<SavedCharges>(_used.Count);
            foreach (var pair in _used) charges.Add(new SavedCharges { artifact = pair.Key.Id, used = pair.Value });
            data.charges = charges.ToArray();
        }

        void ISaveable.LoadFrom(SaveData data, ISaveAssets assets)
        {
            var used = new Dictionary<ArtifactData, int>();
            foreach (SavedCharges saved in data.charges)
            {
                if (assets.FindItem(saved.artifact) is ArtifactData artifact) used[artifact] = saved.used;
                else Debug.LogWarning($"[Save] Artefact « {saved.artifact} » inconnu : charges ignorées.", this);
            }
            RestoreCharges(used);
        }

        public bool CanUse(ItemData item) =>
            item is ArtifactData artifact && ChargesLeft(artifact) > 0 && (_health == null || !_health.IsDead);

        public bool Use(ItemData item) => item is ArtifactData artifact && Discharge(artifact);

        /// <summary>Action UseArtifact : décharge l'artefact porté (<see cref="WornRepulsor"/>) ; faux sans répulsif porté ou sans charge.</summary>
        public bool DischargeWorn()
        {
            ArtifactData worn = WornRepulsor;
            return worn != null && Discharge(worn);
        }

        void OnEnable()
        {
            if (input == null) input = GetComponent<PlayerInputReader>();
            if (input != null) input.UseArtifactPressed += OnUseArtifactPressed;
        }

        void OnUseArtifactPressed() => DischargeWorn();

        /// <summary>
        /// Flash et décharge de <paramref name="artifact"/> ; retire une charge. Faux (rien n'est fait) sans charge,
        /// mort, ou si l'artefact n'est pas dans l'inventaire du joueur (quand il en a un).
        /// </summary>
        public bool Discharge(ArtifactData artifact)
        {
            if (!CanUse(artifact)) return false;
            if (Inventory != null && Inventory.Count(artifact) <= 0) return false;

            ArtifactRepulse r = artifact.Repulse;
            _used[artifact] = (_used.TryGetValue(artifact, out int used) ? used : 0) + 1;
            StartFlash(artifact, r);
            int hits = Repel(r);
            Discharged?.Invoke(artifact, hits);
            return true;
        }

        void StartFlash(ArtifactData artifact, ArtifactRepulse r)
        {
            Color glow = artifact.GlowColor;
            float max = Mathf.Max(glow.maxColorComponent, 1e-4f);
            _flash.color = glow / max;
            _flash.range = r.radius;
            _flashPeak = r.flashIntensity * Mathf.Max(1f, max);
            _flashDuration = Mathf.Max(r.flashDuration, 0.01f);
            _flashTime = 0f;
            _flash.intensity = _flashPeak;
            _flash.enabled = true;
        }

        int Repel(ArtifactRepulse r)
        {
            _hit.Clear();
            foreach (var col in Physics.OverlapSphere(Origin, r.radius, Physics.AllLayers, QueryTriggerInteraction.Collide))
            {
                var target = col.GetComponentInParent<IRepellable>();
                if (target == null || target is Component c && c.transform.IsChildOf(transform)) continue;
                if (_hit.Add(target)) target.RepelByArtifact(r.force, r.duration);
            }
            int count = _hit.Count;
            _hit.Clear();
            return count;
        }

        void Update()
        {
            if (!IsFlashing) return;
            _flashTime += Time.deltaTime;
            float t = Mathf.Clamp01(_flashTime / _flashDuration);
            _flash.intensity = _flashPeak * (1f - t) * (1f - t);
            if (t >= 1f)
            {
                _flash.intensity = 0f;
                _flash.enabled = false;
            }
        }

        void OnDisable()
        {
            if (input != null) input.UseArtifactPressed -= OnUseArtifactPressed;
            if (_flash == null) return;
            _flash.intensity = 0f;
            _flash.enabled = false;
        }
    }
}
