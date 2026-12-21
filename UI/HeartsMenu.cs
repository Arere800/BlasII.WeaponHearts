using BlasII.ModdingAPI;
using BlasII.ModdingAPI.Input;
using BlasII.WeaponHearts.Data;
using BlasII.WeaponHearts.Effects;
using System.Collections.Generic;
using Il2CppTGK.Game.Components.UI;
using UnityEngine;

namespace BlasII.WeaponHearts.UI;

/// <summary>
/// Boton en la pestaña de armas del inventario y ventana de corazones,
/// copiados del boton y la ventana DOMINE de la pestaña Penitente
/// </summary>
internal class HeartsMenu
{
    private enum State { Closed, Opening, Open, Closing }

    private const string BUTTON_NAME = "HeartsButton";
    private const string WINDOW_NAME = "HeartsMenu";
    private const float SEARCH_DELAY = 1f;
    private const string LAYOUTS_PATH = "Content/Layouts/Layouts Content/";

    private State _state = State.Closed;
    private float _time;
    private float _fadeIn = 0.2f;
    private float _fadeOut = 0.4f;
    private float _searchLeft;

    private InventoryWindowLogic _inventory;
    private CanvasGroup _inventoryCanvas;
    private GameObject _weaponsTab;
    private WeaponMemoriesWidget _weaponsWidget;
    private GameObject _button;
    private GameObject _window;
    private CanvasGroup _windowCanvas;
    private int _lastWeaponIdx = -99;
    private HeartsList _list;
    private string _openWeaponId;
    private readonly Dictionary<string, string> _equipped = new();

    // Repeticion al mantener arriba/abajo
    private const float AXIS_DEADZONE = 0.5f;
    private const float REPEAT_DELAY = 0.35f;
    private const float REPEAT_RATE = 0.1f;
    private int _heldDir;
    private float _repeatLeft;

    /// <summary>Objetos equipados: arma (id interno) → id del objeto</summary>
    public IReadOnlyDictionary<string, string> Equipped => _equipped;

    /// <summary>Reemplaza lo equipado (al cargar o empezar una partida) y aplica los efectos</summary>
    public void SetEquipped(Dictionary<string, string> equipped)
    {
        _equipped.Clear();
        if (equipped != null)
        {
            foreach (var pair in equipped)
                _equipped[pair.Key] = pair.Value;
        }

        HeartEffects.Refresh(_equipped.Values);
        ModLog.Info($"Objetos equipados cargados: {_equipped.Count}");
    }

    /// <summary>Frame hasta el que se sigue bloqueando el inventario despues de cerrar</summary>
    public int GuardFrame { get; private set; }

    /// <summary>True mientras la ventana esta abierta o en transicion</summary>
    public bool IsBlocking => _state != State.Closed || Time.frameCount <= GuardFrame;

    /// <summary>Transform del inventario (para saber que bloquear)</summary>
    public Transform InventoryRoot => _inventory != null ? _inventory.transform : null;

    public void OnSceneChanged()
    {
        if (_state != State.Closed)
            ForceClose();

        HeartEffects.Refresh(_equipped.Values);
    }

    public void Update()
    {
        if (!FindInventory())
            return;

        EnsureButton();
        UpdateButtonText();

        switch (_state)
        {
            case State.Closed:
                if (_weaponsTab.activeInHierarchy && Input.GetButtonDown(ButtonType.UIL3))
                    Open();
                break;

            case State.Opening:
                _time += Time.unscaledDeltaTime;
                SetFade(Mathf.Clamp01(_time / _fadeIn));
                if (_time >= _fadeIn)
                    _state = State.Open;
                break;

            case State.Open:
                if (!_weaponsTab.activeInHierarchy)
                    ForceClose();
                else if (Input.GetButtonDown(ButtonType.UICancel) || Input.GetButtonDown(ButtonType.UIL3))
                    StartClosing();
                else
                {
                    HandleListInput();
                    _list.Animate(Time.unscaledDeltaTime);
                }
                break;

            case State.Closing:
                _time += Time.unscaledDeltaTime;
                SetFade(1 - Mathf.Clamp01(_time / _fadeOut));
                if (_time >= _fadeOut)
                    FinishClosing();
                break;
        }
    }

    private static InputHandler Input => Main.WeaponHearts.InputHandler;

    // ---------- Busqueda de objetos del juego ----------

    /// <summary>Busca el inventario del juego (la copia activa, no el prefab)</summary>
    private bool FindInventory()
    {
        if (_inventory != null && _weaponsTab != null)
            return true;

        _searchLeft -= Time.unscaledDeltaTime;
        if (_searchLeft > 0)
            return false;
        _searchLeft = SEARCH_DELAY;

        foreach (var inventory in Resources.FindObjectsOfTypeAll<InventoryWindowLogic>())
        {
            if (!inventory.name.Contains("(Clone)"))
                continue;

            var weaponsTab = inventory.transform.Find(LAYOUTS_PATH + "WeaponMemories");
            if (weaponsTab == null)
                continue;

            _inventory = inventory;
            _inventoryCanvas = inventory.GetComponent<CanvasGroup>();
            _weaponsTab = weaponsTab.gameObject;
            _weaponsWidget = null;
            foreach (var widget in Resources.FindObjectsOfTypeAll<WeaponMemoriesWidget>())
            {
                if (UIHelper.IsChildOf(widget.transform, weaponsTab))
                    _weaponsWidget = widget;
            }
            _button = null;
            _lastWeaponIdx = -99;
            ModLog.Info("Inventario encontrado");
            return true;
        }
        return false;
    }

    /// <summary>Busca la ventana DOMINE original (la copia activa)</summary>
    private static ChallengesMenuLogic FindChallengesMenu()
    {
        foreach (var menu in Resources.FindObjectsOfTypeAll<ChallengesMenuLogic>())
        {
            if (menu.name.Contains("(Clone)"))
                return menu;
        }
        return null;
    }

    // ---------- Boton ----------

    /// <summary>Copia el boton DOMINE de la pestaña Penitente a la pestaña de armas</summary>
    private void EnsureButton()
    {
        if (_button != null)
            return;

        var existing = _weaponsTab.transform.Find(BUTTON_NAME);
        if (existing != null)
        {
            _button = existing.gameObject;
            return;
        }

        var source = _inventory.transform.Find(LAYOUTS_PATH + "PenitentOne/Button");
        if (source == null)
        {
            ModLog.Error("No se encontro el boton DOMINE para copiarlo");
            return;
        }

        _button = Object.Instantiate(source.gameObject, _weaponsTab.transform);
        _button.name = BUTTON_NAME;
        UIHelper.DisableLocalization(_button);
        _lastWeaponIdx = -99;
        ModLog.Info("Boton de corazones creado");
    }

    /// <summary>Cambia el texto del boton segun el arma seleccionada</summary>
    private void UpdateButtonText()
    {
        if (_button == null || _weaponsWidget == null)
            return;

        int idx = _weaponsWidget.currentWeaponIdx;
        if (idx == _lastWeaponIdx)
            return;

        _lastWeaponIdx = idx;
        var label = _button.transform.Find("Exurge/label");
        UIHelper.SetText(label != null ? label.gameObject : null, CurrentMenuName());
    }

    private string CurrentWeaponId()
    {
        if (_weaponsWidget == null)
            return string.Empty;

        int idx = _weaponsWidget.currentWeaponIdx;
        var weapons = _weaponsWidget.weapons;
        if (weapons == null || idx < 0 || idx >= weapons.Count || weapons[idx].weaponID == null)
            return string.Empty;

        return weapons[idx].weaponID.name;
    }

    private string CurrentMenuName() => WeaponNames.GetMenuName(CurrentWeaponId());

    // ---------- Ventana ----------

    /// <summary>Copia la ventana DOMINE y le quita su logica de desafios</summary>
    private bool EnsureWindow()
    {
        if (_window != null)
            return true;

        var source = FindChallengesMenu();
        if (source == null)
        {
            ModLog.Error("No se encontro la ventana DOMINE para copiarla");
            return false;
        }

        _fadeIn = source.fadeInTime;
        _fadeOut = source.fadeOutTime;

        _window = Object.Instantiate(source.gameObject, source.transform.parent);
        _window.name = WINDOW_NAME;
        _window.SetActive(false);
        Object.DestroyImmediate(_window.GetComponent<ChallengesMenuLogic>());

        UIHelper.DisableLocalization(_window);
        DisableNavigation(_window);
        _list = new HeartsList(_window.transform);

        _windowCanvas = _window.GetComponent<CanvasGroup>();
        ModLog.Info("Ventana de corazones creada");
        return true;
    }

    private void Open()
    {
        if (!EnsureWindow())
            return;

        var caption = _window.transform.Find("title/caption");
        UIHelper.SetText(caption != null ? caption.gameObject : null, CurrentMenuName());

        // Se relee el archivo cada vez que se abre, para ver los cambios sin reiniciar el juego
        HeartDatabase.Load(Main.WeaponHearts);

        _openWeaponId = CurrentWeaponId();
        _lastWeaponIdx = -99; // vuelve a poner el texto del boton (por si cambio el idioma)
        _equipped.TryGetValue(_openWeaponId, out var equippedId);
        _list.Fill(HeartDatabase.GetItems(_openWeaponId), equippedId);
        _heldDir = 0;

        _window.transform.SetAsLastSibling();
        _window.SetActive(true);
        SetFade(0);

        _state = State.Opening;
        _time = 0;
    }

    private void StartClosing()
    {
        _state = State.Closing;
        _time = 0;
    }

    private void FinishClosing()
    {
        SetFade(0);
        if (_window != null)
            _window.SetActive(false);

        _state = State.Closed;
        GuardFrame = Time.frameCount + 2;
    }

    /// <summary>Cierra al instante (por ejemplo si se cerro el inventario o cambio la escena)</summary>
    private void ForceClose()
    {
        FinishClosing();
    }

    // ---------- Lista ----------

    /// <summary>Arriba/abajo para moverse, confirmar para equipar</summary>
    private void HandleListInput()
    {
        float axis = Input.GetAxis(AxisType.UIVertical);
        int dir = axis > AXIS_DEADZONE ? -1 : axis < -AXIS_DEADZONE ? 1 : 0;

        if (dir == 0)
        {
            _heldDir = 0;
        }
        else if (dir != _heldDir)
        {
            _heldDir = dir;
            _repeatLeft = REPEAT_DELAY;
            _list.Move(dir);
        }
        else
        {
            _repeatLeft -= Time.unscaledDeltaTime;
            if (_repeatLeft <= 0)
            {
                _repeatLeft = REPEAT_RATE;
                _list.Move(dir);
            }
        }

        if (Input.GetButtonDown(ButtonType.UIConfirm))
        {
            string equipped = _list.ToggleEquip();
            if (equipped == null)
                _equipped.Remove(_openWeaponId);
            else
                _equipped[_openWeaponId] = equipped;
            ModLog.Info($"{_openWeaponId}: equipado {equipped ?? "nada"}");
            HeartEffects.Refresh(_equipped.Values);
        }
    }

    /// <summary>Apaga la navegacion propia de la ventana copiada (la manejamos nosotros)</summary>
    private static void DisableNavigation(GameObject window)
    {
        foreach (var component in window.GetComponentsInChildren<Component>(true))
        {
            if (component == null || !component.GetIl2CppType().Name.StartsWith("UINavigable"))
                continue;

            var behaviour = component.TryCast<Behaviour>();
            if (behaviour != null)
                behaviour.enabled = false;
        }
    }

    /// <summary>0 = se ve el inventario, 1 = se ve la ventana de corazones</summary>
    private void SetFade(float amount)
    {
        if (_windowCanvas != null)
            _windowCanvas.alpha = amount;
        if (_inventoryCanvas != null)
            _inventoryCanvas.alpha = 1 - amount;
    }
}
