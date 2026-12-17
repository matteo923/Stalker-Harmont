using UnityEngine;

namespace Harmont.Core
{
    /// <summary>
    /// Objet interactif de test : alterne sa couleur et l'écrit dans la console à chaque interaction.
    /// </summary>
    public sealed class DebugInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] string prompt = "Tester";
        [SerializeField] Color activeColor = new Color(0.9f, 0.6f, 0.1f);

        Renderer _renderer;
        MaterialPropertyBlock _block;
        int _baseColorId;
        bool _active;

        public string Prompt => prompt;

        void Awake()
        {
            _renderer = GetComponent<Renderer>();
            _block = new MaterialPropertyBlock();
            _baseColorId = Shader.PropertyToID("_BaseColor");
        }

        public bool CanInteract(GameObject interactor) => isActiveAndEnabled;

        public void Interact(GameObject interactor)
        {
            _active = !_active;
            if (_renderer != null)
            {
                if (_active)
                {
                    _block.SetColor(_baseColorId, activeColor);
                    _renderer.SetPropertyBlock(_block);
                }
                else
                {
                    _renderer.SetPropertyBlock(null);
                }
            }
            Debug.Log($"[DebugInteractable] {name} : interaction par {interactor.name} ({(_active ? "actif" : "inactif")}).", this);
        }
    }
}
