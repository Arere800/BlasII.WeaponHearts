using BlasII.ModdingAPI;
using BlasII.ModdingAPI.Input;
using BlasII.WeaponHearts.Data;
using BlasII.WeaponHearts.Effects;
using System.Collections.Generic;
using Il2CppTGK.Game;
using Il2CppTGK.Game.Components.UI;
using Il2CppTGK.InputSystem;
using UnityEngine;

namespace BlasII.WeaponHearts.UI;

/// <summary>
/// Boton en la pestaña de armas del inventario y ventana de corazones,
/// copiados del boton y la ventana DOMINE de la pestaña Penitente.
/// Desde el inventario la ventana es solo para consultar;
/// para equipar hay que abrirla (con N) desde el menu del reclinatorio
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
    private GameObject _loreButton;
    private RectTransform _loreTemplate;
    private const float LORE_GAP = 24;
    private GameObject _loreLabel;
    private string _loreText;
    private string _openWeaponId;
    private readonly Dictionary<string, string> _equipped = new();

    // Reclinatorio (prie dieu)
    private PrieuDieuMenuLogic _prieDieu;
    private CanvasGroup _prieDieuCanvas;
    private bool _fromPrieDieu;
    private readonly List<string> _prieDieuWeapons = new();
    private int _prieDieuWeaponIdx;
    private int _heldHorizontal;
    private float _repeatHorizontalLeft;

    // Donde va la ventana: con el inventario (Interfaces) o con el reclinatorio (InGame)
    private Transform _inventoryWindowParent;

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

        HeartEffects.Refresh(_equipped);
        ModLog.Info($"Objetos equipados cargados: {_equipped.Count}");
    }

    /// <summary>Frame hasta el que se sigue bloqueando el inventario despues de cerrar</summary>
    public int GuardFrame { get; private set; }

    /// <summary>True mientras la ventana esta abierta o en transicion</summary>
    public bool IsBlocking => _state != State.Closed || Time.frameCount <= GuardFrame;

    /// <summary>Ventana de fondo que hay que bloquear (el inventario o el menu del reclinatorio)</summary>
    public Transform BlockRoot => _fromPrieDieu
        ? (_prieDieu != null ? _prieDieu.transform : null)
        : (_inventory != null ? _inventory.transform : null);

    /// <summary>True mientras el jugador esta arrodillado en un reclinatorio</summary>
    public bool IsKneeling
    {
        get
        {
            var prieDieu = FindPrieDieuMenu();
            return prieDieu != null && prieDieu.gameObject.activeInHierarchy;
        }
    }

    /// <summary>True si la ventana se abrio desde el reclinatorio (ahi si se puede equipar)</summary>
    public bool FromPrieDieu => _fromPrieDieu;

    public void OnSceneChanged()
    {
        if (_state != State.Closed)
            ForceClose();

        HeartEffects.Refresh(_equipped);
    }

    public void Update()
    {
        bool hasInventory = FindInventory();
        if (hasInventory)
        {
            EnsureButton();
            UpdateButtonText();
        }

        switch (_state)
        {
            case State.Closed:
                if (!Input.GetButtonDown(ButtonType.UIL3))
                    break;
                if (hasInventory && _weaponsTab.activeInHierarchy)
                    OpenFromInventory();
                else if (IsPrieDieuMenuFocused())
                    OpenFromPrieDieu();
                break;

            case State.Opening:
                _time += Time.unscaledDeltaTime;
                SetFade(Mathf.Clamp01(_time / _fadeIn));
                if (_time >= _fadeIn)
                    _state = State.Open;
                break;

            case State.Open:
                if (!IsContextActive())
                    ForceClose();
                else if (Input.GetButtonDown(ButtonType.UICancel) || Input.GetButtonDown(ButtonType.UIL3))
                    StartClosing();
                else
                {
                    if (_fromPrieDieu)
                        HandleWeaponSwitch();
                    HandleListInput();
                    if (Input.GetButtonDown(ButtonType.UITopRow2))
                        _list.ToggleLore();
                    UpdateLoreButton();
                    _list.Scroll(GetScrollAxis(), Time.unscaledDeltaTime);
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

    /// <summary>La ventana de fondo sigue abierta (si no, se cierra la nuestra)</summary>
    private bool IsContextActive()
    {
        if (_fromPrieDieu)
            return _prieDieu != null && _prieDieu.gameObject.activeInHierarchy;
        return _weaponsTab != null && _weaponsTab.activeInHierarchy;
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

    /// <summary>
    /// Busca la ventana DOMINE para copiarla: la copia que crea el juego si existe,
    /// y si no (fuera de NG+ o sin haber abierto DOMINE) la plantilla original, que siempre esta cargada
    /// </summary>
    private static ChallengesMenuLogic FindChallengesMenu(out bool isTemplate)
    {
        ChallengesMenuLogic template = null;
        foreach (var menu in Resources.FindObjectsOfTypeAll<ChallengesMenuLogic>())
        {
            if (menu.name.Contains("(Clone)"))
            {
                isTemplate = false;
                return menu;
            }
            template ??= menu;
        }

        isTemplate = template != null;
        return template;
    }

    // ---------- Reclinatorio ----------

    /// <summary>Busca el menu del reclinatorio (la copia que usa el juego)</summary>
    private PrieuDieuMenuLogic FindPrieDieuMenu()
    {
        if (_prieDieu != null)
            return _prieDieu;

        foreach (var menu in Resources.FindObjectsOfTypeAll<PrieuDieuMenuLogic>())
        {
            if (menu.name.Contains("(Clone)"))
            {
                _prieDieu = menu;
                _prieDieuCanvas = menu.GetComponent<CanvasGroup>() ?? menu.gameObject.AddComponent<CanvasGroup>();
                break;
            }
        }
        return _prieDieu;
    }

    /// <summary>
    /// True si el jugador esta arrodillado con el menu del reclinatorio a la vista
    /// (no dentro del retablo, el confesor u otra ventana abierta desde ahi)
    /// </summary>
    private bool IsPrieDieuMenuFocused()
    {
        var prieDieu = FindPrieDieuMenu();
        if (prieDieu == null || !prieDieu.gameObject.activeInHierarchy)
            return false;

        foreach (var window in Resources.FindObjectsOfTypeAll<UIWindowLogic>())
        {
            if (window == null || !window.gameObject.activeInHierarchy || window.Pointer == prieDieu.Pointer)
                continue;

            // Solo cuentan las ventanas de menus (retablo, confesor...), que estan en "Interfaces".
            // Las del juego (vida, fervor, avisos de zona...) estan en otras capas y siempre estan abiertas
            var parent = window.transform.parent;
            if (parent != null && parent.name == "Interfaces")
                return false;
        }
        return true;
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

        var source = FindChallengesMenu(out bool isTemplate);
        if (source == null)
        {
            ModLog.Error("No se encontro la ventana DOMINE para copiarla");
            return false;
        }

        // La copia del juego esta junto al inventario; la plantilla no tiene padre, asi que se usa el del inventario
        _inventoryWindowParent = !isTemplate ? source.transform.parent
            : _inventory != null ? _inventory.transform.parent : null;
        if (_inventoryWindowParent == null)
        {
            ModLog.Error("No se encontro donde poner la ventana de corazones");
            return false;
        }

        _fadeIn = source.fadeInTime;
        _fadeOut = source.fadeOutTime;

        // Se apaga la original un momento para que la copia nazca apagada
        // (asi no se ejecuta la logica de desafios antes de quitarla)
        bool wasActive = source.gameObject.activeSelf;
        source.gameObject.SetActive(false);
        _window = Object.Instantiate(source.gameObject, _inventoryWindowParent);
        source.gameObject.SetActive(wasActive);

        _window.name = WINDOW_NAME;
        Object.DestroyImmediate(_window.GetComponent<ChallengesMenuLogic>());

        // Solo se apaga la traduccion del juego en los textos que cambiamos nosotros;
        // el resto (como el boton "Volver") lo sigue traduciendo el juego
        foreach (string path in new[] { "title/caption", "RightSide/Description/viewport/Content/UI PixelText With Shadow", "RightSide/Retribution/UI PixelText With Shadow Header", "LeftSide/Chalenges list/Content/Template" })
        {
            var child = _window.transform.Find(path);
            if (child != null)
                UIHelper.DisableLocalization(child.gameObject);
        }
        DisableNavigation(_window);
        // El boton "Aplicar" de DOMINE no se usa (en la plantilla sale encima de "Volver")
        var apply = _window.transform.Find("LeftSide/Buttons/Apply");
        if (apply != null)
            apply.gameObject.SetActive(false);

        _list = new HeartsList(_window.transform);
        CreateLoreButton();

        _windowCanvas = _window.GetComponent<CanvasGroup>();
        ModLog.Info(isTemplate ? "Ventana de corazones creada (desde la plantilla)" : "Ventana de corazones creada");
        return true;
    }

    /// <summary>
    /// Boton "Lore" abajo, como en el inventario: se copia el boton "Volver" de la ventana
    /// y se le pone la misma entrada que usa el inventario para la historia (UI TopRow 2, Shift)
    /// </summary>
    private void CreateLoreButton()
    {
        var buttons = _window.transform.Find("LeftSide/Buttons");
        if (buttons == null)
            return;

        Transform template = null;
        for (int i = 0; i < buttons.childCount; i++)
        {
            var child = buttons.GetChild(i);
            if (child.name != "Apply" && child.GetComponent<UIButtonIcon>() != null)
            {
                template = child;
                break;
            }
        }
        if (template == null)
        {
            ModLog.Error("No se encontro un boton para copiar el de Lore");
            return;
        }

        InputData loreInput = null;
        foreach (var data in Resources.FindObjectsOfTypeAll<InputData>())
        {
            if (data.name == "UI TopRow 2")
            {
                loreInput = data;
                break;
            }
        }

        _loreTemplate = template.TryCast<RectTransform>();
        _loreButton = Object.Instantiate(template.gameObject, buttons);
        _loreButton.name = "LoreButton";
        _loreButton.transform.SetSiblingIndex(0);

        var icon = _loreButton.GetComponent<UIButtonIcon>();
        if (icon != null && loreInput != null)
            icon.input = loreInput;

        _loreLabel = _loreButton.transform.Find("label")?.gameObject;
        if (_loreLabel != null)
            UIHelper.DisableLocalization(_loreLabel);
        _loreText = null;
        _loreButton.SetActive(false);
    }

    /// <summary>Solo se ve si el objeto tiene historia; el texto dice a que se cambia</summary>
    private void UpdateLoreButton()
    {
        if (_loreButton == null)
            return;

        bool show = _list.HasLore;
        if (_loreButton.activeSelf != show)
            _loreButton.SetActive(show);
        if (!show)
            return;

        string text = _list.ShowingLore ? Loc.Get("menu.description", "DESCRIPCION") : Loc.Get("menu.lore", "Lore");
        if (text != _loreText)
        {
            _loreText = text;
            UIHelper.SetText(_loreLabel, text);
        }
        PlaceLoreButton();
    }

    private static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3> _corners = new(4);

    /// <summary>
    /// Los botones de esta ventana no se acomodan solos: el de Lore se pone a la izquierda de "Volver".
    /// Se revisa cada frame porque el ancho cambia con el texto (Lore / Descripcion)
    /// </summary>
    private void PlaceLoreButton()
    {
        var lore = _loreButton.transform.TryCast<RectTransform>();
        if (lore == null || _loreTemplate == null)
            return;
        var parent = lore.parent;

        _loreTemplate.GetWorldCorners(_corners);
        float templateLeft = parent.InverseTransformPoint(_corners[0]).x;
        lore.GetWorldCorners(_corners);
        float loreRight = parent.InverseTransformPoint(_corners[2]).x;

        float shift = Mathf.Round(templateLeft - LORE_GAP - loreRight);
        if (Mathf.Abs(shift) >= 1)
        {
            var pos = lore.anchoredPosition;
            lore.anchoredPosition = new Vector2(pos.x + shift, _loreTemplate.anchoredPosition.y);
        }
    }

    /// <summary>Desde la pestaña de armas del inventario: solo consultar, del arma seleccionada</summary>
    private void OpenFromInventory()
    {
        if (!EnsureWindow())
            return;

        _fromPrieDieu = false;
        SetWindowParent(_inventoryWindowParent);
        ReloadData();

        _openWeaponId = CurrentWeaponId();
        _lastWeaponIdx = -99; // vuelve a poner el texto del boton (por si cambio el idioma)
        FillList(CurrentMenuName());
        ShowWindow();
    }

    /// <summary>Desde el menu del reclinatorio: se puede equipar, y se cambia de arma con izquierda/derecha</summary>
    private void OpenFromPrieDieu()
    {
        if (_inventory == null)
            FindInventory();
        if (!EnsureWindow())
            return;

        ReloadData();

        // Solo las armas que tienen algun objeto
        _prieDieuWeapons.Clear();
        foreach (string weapon in HeartDatabase.WEAPONS)
        {
            if (HeartDatabase.GetItems(weapon).Count > 0)
                _prieDieuWeapons.Add(weapon);
        }
        if (_prieDieuWeapons.Count == 0)
        {
            ModLog.Info("No hay objetos para ninguna arma");
            return;
        }

        _fromPrieDieu = true;
        SetWindowParent(_prieDieu.transform.parent);
        _prieDieuWeaponIdx = Mathf.Clamp(_prieDieuWeaponIdx, 0, _prieDieuWeapons.Count - 1);
        _heldHorizontal = 0;
        FillPrieDieuWeapon();
        ShowWindow();
    }

    /// <summary>Se releen las carpetas cada vez que se abre, para ver los cambios sin reiniciar el juego</summary>
    private void ReloadData()
    {
        HeartDatabase.Load();
        _list.ClearCache();
    }

    private void FillPrieDieuWeapon()
    {
        _openWeaponId = _prieDieuWeapons[_prieDieuWeaponIdx];
        string title = WeaponNames.GetMenuName(_openWeaponId);
        if (_prieDieuWeapons.Count > 1)
            title = $"< {title} >";
        FillList(title);
    }

    private void FillList(string title)
    {
        var caption = _window.transform.Find("title/caption");
        UIHelper.SetText(caption != null ? caption.gameObject : null, title);

        _equipped.TryGetValue(_openWeaponId, out var equippedId);
        _list.Fill(HeartDatabase.GetItems(_openWeaponId), equippedId);
        _heldDir = 0;
    }

    private void ShowWindow()
    {
        _window.transform.SetAsLastSibling();
        _window.SetActive(true);
        SetFade(0);

        _state = State.Opening;
        _time = 0;
    }

    private void SetWindowParent(Transform parent)
    {
        if (parent != null && _window.transform.parent != parent)
            _window.transform.SetParent(parent, false);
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
            // Solo se equipa en el reclinatorio (salvo que la opcion EquipAnywhere este activada)
            var config = Main.WeaponHearts.Config;
            if (!_fromPrieDieu && (config == null || !config.EquipAnywhere))
            {
                _list.ShowNotice(Loc.Get("menu.prieDieuOnly", "SOLO EN UN RECLINATORIO"));
                return;
            }

            string equipped = _list.ToggleEquip();
            if (equipped == null)
                _equipped.Remove(_openWeaponId);
            else
                _equipped[_openWeaponId] = equipped;
            ModLog.Info($"{_openWeaponId}: equipado {equipped ?? "nada"}");
            HeartEffects.Refresh(_equipped);
        }
    }

    // ---------- Desplazar la descripcion (stick derecho / I y K) ----------

    private InputData _scrollUp, _scrollDown;
    private bool _scrollSearched;

    /// <summary>+1 = subir, -1 = bajar. Usa las mismas entradas que el juego para sus textos largos</summary>
    private float GetScrollAxis()
    {
        var input = CoreCache.Input;
        if (input == null)
            return 0;

        if (_scrollUp == null || _scrollDown == null)
        {
            if (_scrollSearched)
                return 0;
            _scrollSearched = true;

            foreach (var data in Resources.FindObjectsOfTypeAll<InputData>())
            {
                if (data.name == "UI Vertical Right +")
                    _scrollUp = data;
                else if (data.name == "UI Vertical Right -")
                    _scrollDown = data;
            }
            if (_scrollUp == null || _scrollDown == null)
                return 0;
        }

        float up = input.GetAxis(_scrollUp);
        if (Mathf.Abs(up) > AXIS_DEADZONE)
            return up;
        float down = input.GetAxis(_scrollDown);
        return Mathf.Abs(down) > AXIS_DEADZONE ? -Mathf.Abs(down) : 0;
    }

    /// <summary>Izquierda/derecha: cambiar de arma (solo desde el reclinatorio)</summary>
    private void HandleWeaponSwitch()
    {
        if (_prieDieuWeapons.Count < 2)
            return;

        float axis = Input.GetAxis(AxisType.UIHorizontal);
        int dir = axis > AXIS_DEADZONE ? 1 : axis < -AXIS_DEADZONE ? -1 : 0;

        if (dir == 0)
        {
            _heldHorizontal = 0;
            return;
        }
        if (dir == _heldHorizontal)
        {
            _repeatHorizontalLeft -= Time.unscaledDeltaTime;
            if (_repeatHorizontalLeft > 0)
                return;
            _repeatHorizontalLeft = REPEAT_DELAY;
        }
        else
        {
            _heldHorizontal = dir;
            _repeatHorizontalLeft = REPEAT_DELAY;
        }

        int count = _prieDieuWeapons.Count;
        _prieDieuWeaponIdx = (_prieDieuWeaponIdx + dir + count) % count;
        FillPrieDieuWeapon();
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

    /// <summary>0 = se ve la ventana de fondo (inventario o reclinatorio), 1 = se ve la ventana de corazones</summary>
    private void SetFade(float amount)
    {
        if (_windowCanvas != null)
            _windowCanvas.alpha = amount;

        var background = _fromPrieDieu ? _prieDieuCanvas : _inventoryCanvas;
        if (background != null)
            background.alpha = 1 - amount;
    }
}
