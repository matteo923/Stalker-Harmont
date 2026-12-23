using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Harmont.Player
{
    /// <summary>
    /// Seul point d'accès aux entrées joueur (map Player des actions project-wide).
    /// États continus exposés en propriétés, actions ponctuelles en événements.
    /// </summary>
    public sealed class PlayerInputReader : MonoBehaviour
    {
        const string MapName = "Player";

        InputAction _move, _look, _run, _aim, _throwBolt;
        InputAction _fire, _flashlight, _shoulderSwap, _interact, _inventory, _reload, _pause, _quickHeal, _useArtifact, _weapon1, _weapon2, _fireMode, _leanLeft, _leanRight, _journal;

        public Vector2 Move => _move != null ? _move.ReadValue<Vector2>() : Vector2.zero;
        public Vector2 Look => _look != null ? _look.ReadValue<Vector2>() : Vector2.zero;
        /// <summary>Vrai si Look vient d'un pointeur (delta en pixels, à ne pas multiplier par deltaTime).</summary>
        public bool IsLookFromPointer => _look?.activeControl?.device is Pointer;
        public bool IsRunning => _run != null && _run.IsPressed();
        public bool IsAiming => _aim != null && _aim.IsPressed();
        /// <summary>Vrai tant que la détente est tenue (tir automatique).</summary>
        public bool IsFireHeld => _fire != null && _fire.IsPressed();
        public bool IsThrowHeld => _throwBolt != null && _throwBolt.IsPressed();
        /// <summary>Buste penché : -1 à gauche, 1 à droite, 0 si aucune touche ou les deux sont tenues.</summary>
        public int Lean => _leanLeft == null ? 0 : (_leanRight.IsPressed() ? 1 : 0) - (_leanLeft.IsPressed() ? 1 : 0);

        public event Action FirePressed;
        public event Action ThrowBoltReleased;
        public event Action FlashlightPressed;
        public event Action ShoulderSwapPressed;
        public event Action InteractPressed;
        public event Action InventoryPressed;
        public event Action ReloadPressed;
        public event Action PausePressed;
        public event Action QuickHealPressed;
        public event Action UseArtifactPressed;
        public event Action Weapon1Pressed;
        public event Action Weapon2Pressed;
        public event Action FireModePressed;
        public event Action JournalPressed;

        void Awake()
        {
            InputActionAsset asset = InputSystem.actions;
            if (asset == null)
            {
                Debug.LogError("[PlayerInputReader] Aucune action project-wide (Tools/Harmont/Setup Input).", this);
                enabled = false;
                return;
            }

            InputActionMap map = asset.FindActionMap(MapName, true);
            _move = map.FindAction("Move", true);
            _look = map.FindAction("Look", true);
            _run = map.FindAction("Run", true);
            _aim = map.FindAction("Aim", true);
            _throwBolt = map.FindAction("ThrowBolt", true);
            _fire = map.FindAction("Fire", true);
            _flashlight = map.FindAction("Flashlight", true);
            _shoulderSwap = map.FindAction("ShoulderSwap", true);
            _interact = map.FindAction("Interact", true);
            _inventory = map.FindAction("Inventory", true);
            _reload = map.FindAction("Reload", true);
            _pause = map.FindAction("Pause", true);
            _quickHeal = map.FindAction("QuickHeal", true);
            _useArtifact = map.FindAction("UseArtifact", true);
            _weapon1 = map.FindAction("Weapon1", true);
            _weapon2 = map.FindAction("Weapon2", true);
            _fireMode = map.FindAction("FireMode", true);
            _leanLeft = map.FindAction("LeanLeft", true);
            _leanRight = map.FindAction("LeanRight", true);
            _journal = map.FindAction("Journal", true);
        }

        void OnEnable()
        {
            if (_move == null) return;
            _fire.performed += OnFire;
            _throwBolt.performed += OnThrowBolt;
            _flashlight.performed += OnFlashlight;
            _shoulderSwap.performed += OnShoulderSwap;
            _interact.performed += OnInteract;
            _inventory.performed += OnInventory;
            _reload.performed += OnReload;
            _pause.performed += OnPause;
            _quickHeal.performed += OnQuickHeal;
            _useArtifact.performed += OnUseArtifact;
            _weapon1.performed += OnWeapon1;
            _weapon2.performed += OnWeapon2;
            _fireMode.performed += OnFireMode;
            _journal.performed += OnJournal;
        }

        void OnDisable()
        {
            if (_move == null) return;
            _fire.performed -= OnFire;
            _throwBolt.performed -= OnThrowBolt;
            _flashlight.performed -= OnFlashlight;
            _shoulderSwap.performed -= OnShoulderSwap;
            _interact.performed -= OnInteract;
            _inventory.performed -= OnInventory;
            _reload.performed -= OnReload;
            _pause.performed -= OnPause;
            _quickHeal.performed -= OnQuickHeal;
            _useArtifact.performed -= OnUseArtifact;
            _weapon1.performed -= OnWeapon1;
            _weapon2.performed -= OnWeapon2;
            _fireMode.performed -= OnFireMode;
            _journal.performed -= OnJournal;
        }

        void OnFire(InputAction.CallbackContext _) => FirePressed?.Invoke();

        // ThrowBolt est en press(behavior=2) : performed à l'appui ET au relâchement.
        void OnThrowBolt(InputAction.CallbackContext ctx)
        {
            if (!ctx.ReadValueAsButton()) ThrowBoltReleased?.Invoke();
        }

        void OnFlashlight(InputAction.CallbackContext _) => FlashlightPressed?.Invoke();
        void OnShoulderSwap(InputAction.CallbackContext _) => ShoulderSwapPressed?.Invoke();
        void OnInteract(InputAction.CallbackContext _) => InteractPressed?.Invoke();
        void OnInventory(InputAction.CallbackContext _) => InventoryPressed?.Invoke();
        void OnReload(InputAction.CallbackContext _) => ReloadPressed?.Invoke();
        void OnPause(InputAction.CallbackContext _) => PausePressed?.Invoke();
        void OnQuickHeal(InputAction.CallbackContext _) => QuickHealPressed?.Invoke();
        void OnUseArtifact(InputAction.CallbackContext _) => UseArtifactPressed?.Invoke();
        void OnWeapon1(InputAction.CallbackContext _) => Weapon1Pressed?.Invoke();
        void OnWeapon2(InputAction.CallbackContext _) => Weapon2Pressed?.Invoke();
        void OnFireMode(InputAction.CallbackContext _) => FireModePressed?.Invoke();
        void OnJournal(InputAction.CallbackContext _) => JournalPressed?.Invoke();
    }
}
