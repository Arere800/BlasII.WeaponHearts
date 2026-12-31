using BlasII.ModdingAPI;
using BlasII.WeaponHearts.Data;
using Il2CppTGK.Game.Components.UI;
using Il2CppTMPro;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BlasII.WeaponHearts.UI;

/// <summary>
/// Maneja la lista de la ventana (filas copiadas de la plantilla de DOMINE),
/// la seleccion y la descripcion de la derecha
/// </summary>
internal class HeartsList
{
    private readonly Transform _content;
    private readonly GameObject _template;
    private readonly GameObject _description;
    private readonly GameObject _header;
    private readonly Image _image;
    private readonly Sprite _defaultSprite;
    private readonly Image _customFrame;
    private readonly Image _customHeart;
    private readonly Dictionary<string, Sprite> _frameSprites = new();


    /// <summary>Cada pixel de las imagenes propias se dibuja como un bloque de 3x3 (como el resto del juego)</summary>
    private const float PIXEL_SCALE = 3;
    private Sprite _equippedSprite;
    private bool _searchedEquippedSprite;
    private readonly Dictionary<string, List<Sprite>> _customFrames = new();
    private readonly Dictionary<string, Sprite> _customIcons = new();

    // Animacion de la imagen grande
    private List<Sprite> _frames;
    private float _frameTimer;
    private int _frame;

    private readonly Sprite _radioNormalChecked, _radioNormalUnchecked;
    private readonly Sprite _radioSelectedChecked, _radioSelectedUnchecked;
    private readonly Color _colorNormal, _colorSelected;

    // Desplazamiento de la descripcion larga (I/K)
    private readonly RectTransform _scrollContent;
    private readonly RectTransform _scrollViewport;
    private readonly GameObject _scrollHint;
    private float _scrollPos;
    private readonly RectTransform _descriptionArea;
    private readonly TMP_Text _descriptionText;
    private const float FRAME_MARGIN = 12;
    private const float SCROLL_SPEED = 500;

    private readonly List<GameObject> _rows = new();
    private List<HeartInfo> _items = new();
    private int _selected;
    private string _equippedId;

    public int Count => _items.Count;
    public HeartInfo SelectedItem => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    // Historia (lore): Shift cambia el panel entre la descripcion y la historia
    private bool _showLore;
    public bool HasLore => !string.IsNullOrWhiteSpace(SelectedItem?.DisplayLore);
    public bool ShowingLore => _showLore && HasLore;

    /// <summary>Cambia entre la descripcion y la historia del objeto seleccionado</summary>
    public void ToggleLore()
    {
        if (!HasLore)
            return;
        _showLore = !_showLore;
        ResetScroll();
        UpdateDescription();
    }

    private void UpdateDescription()
    {
        var item = SelectedItem;
        string text = item == null ? string.Empty : ShowingLore ? item.DisplayLore : item.DisplayDescription;
        UIHelper.SetText(_description, text);
        _descriptionText?.ForceMeshUpdate();
        // El tamaño del texto cambia: se recalcula si hace falta la barra
        ApplyScroll();
    }

    public HeartsList(Transform window)
    {
        _content = window.Find("LeftSide/Chalenges list/Content");
        // Solo el texto: dentro de Description tambien estan los iconos de desplazamiento (no hay que cambiarles el texto)
        _description = window.Find("RightSide/Description/viewport/Content/UI PixelText With Shadow")?.gameObject;
        // El desplazamiento lo hacemos nosotros; el componente del juego se apaga para que no interfiera
        var description = window.Find("RightSide/Description");
        if (description != null)
        {
            var scrollable = UIHelper.Get<UIScrollableText>(description);
            if (scrollable != null)
                scrollable.enabled = false;
            _scrollViewport = description.Find("viewport")?.TryCast<RectTransform>();
            _scrollContent = description.Find("viewport/Content")?.TryCast<RectTransform>();
            _scrollHint = description.Find("Scroll")?.gameObject;
            _descriptionArea = description.TryCast<RectTransform>();
            // El texto esta dentro de la sombra: UI PixelText With Shadow/textUnder/text
            var pixelText = description.Find("viewport/Content/UI PixelText With Shadow");
            // (GetComponentInChildren<TMP_Text> falla con IL2CPP: se buscan los componentes uno por uno)
            if (pixelText != null)
            {
                foreach (var component in pixelText.GetComponentsInChildren<Component>(true))
                {
                    _descriptionText = component != null ? component.TryCast<TMP_Text>() : null;
                    if (_descriptionText != null)
                        break;
                }
            }
            if (_descriptionText == null)
                ModLog.Error("No se encontro el texto de la descripcion para medirlo");
        }
        _header = window.Find("RightSide/Retribution/UI PixelText With Shadow Header")?.gameObject;
        _image = UIHelper.Get<Image>(window.Find("RightSide/Retribution/image"));
        _defaultSprite = _image != null ? _image.sprite : null;
        if (_image != null)
        {
            // Imagenes propias: marco (fondo) y corazon, como hijos de la imagen original
            // para no alterar el acomodo de la ventana
            _customFrame = CreateChildImage(_image.transform, "HeartFrame");
            _customHeart = CreateChildImage(_image.transform, "HeartCustom");
        }

        var templateTransform = _content != null ? _content.Find("Template") : null;
        _template = templateTransform != null ? templateTransform.gameObject : null;

        // Sprites y colores de la plantilla original
        var selectable = _template != null ? UIHelper.Get<UISelectableChallenge>(_template.transform) : null;
        if (selectable != null)
        {
            _radioNormalChecked = selectable.radioNormalChecked;
            _radioNormalUnchecked = selectable.radioNormalUnChecked;
            _radioSelectedChecked = selectable.radioSelectedChecked;
            _radioSelectedUnchecked = selectable.radioSelectedUnChecked;
            _colorNormal = selectable.colorTextNormal;
            _colorSelected = selectable.colorTextSelected;
        }

        // Borrar las filas de desafios que venian copiadas
        if (_content != null)
        {
            for (int i = _content.childCount - 1; i >= 0; i--)
            {
                var child = _content.GetChild(i).gameObject;
                if (child != _template)
                    Object.DestroyImmediate(child);
            }
        }
    }

    /// <summary>Llena la lista con los objetos de un arma</summary>
    public void Fill(List<HeartInfo> items, string equippedId)
    {
        foreach (var row in _rows)
            Object.Destroy(row);
        _rows.Clear();

        _items = items;
        _equippedId = equippedId;
        _selected = 0;

        if (_template == null || _content == null)
            return;

        for (int i = 0; i < items.Count; i++)
        {
            var row = Object.Instantiate(_template, _content);
            row.name = "Heart_" + i;
            Object.DestroyImmediate(UIHelper.Get<UISelectableChallenge>(row.transform));
            UIHelper.DisableLocalization(row);

            var hint = row.transform.Find("element/Button");
            if (hint != null)
                hint.gameObject.SetActive(false);

            UIHelper.SetText(row.transform.Find("element/Caption")?.gameObject, items[i].DisplayName);

            var icon = GetCustomIcon(items[i]);
            var iconImage = UIHelper.Get<Image>(row.transform.Find("element/Imagen"));
            if (icon != null && iconImage != null)
                iconImage.sprite = icon;
            row.SetActive(true);
            _rows.Add(row);
        }

        Refresh();
    }

    /// <summary>Mueve la seleccion (dir = -1 arriba, +1 abajo)</summary>
    public bool Move(int dir)
    {
        if (_items.Count == 0)
            return false;

        int next = Mathf.Clamp(_selected + dir, 0, _items.Count - 1);
        if (next == _selected)
            return false;

        _selected = next;
        Refresh();
        return true;
    }

    /// <summary>Equipa o quita el objeto seleccionado. Devuelve el id equipado</summary>
    public string ToggleEquip()
    {
        var item = SelectedItem;
        if (item == null)
            return _equippedId;

        _equippedId = _equippedId == item.Id ? null : item.Id;
        Refresh();
        return _equippedId;
    }

    /// <summary>Actualiza el aspecto de todas las filas y la descripcion</summary>
    private void Refresh()
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            bool selected = i == _selected;
            bool equipped = _items[i].Id == _equippedId;
            var row = _rows[i].transform;

            SetActive(row.Find("Chreub Cursor"), selected);
            SetActive(row.Find("element/selectedBg"), selected);
            SetActive(row.Find("element/normalBg"), !selected);

            var radio = UIHelper.Get<Image>(row.Find("element/Selector"));
            if (radio != null)
            {
                radio.sprite = selected
                    ? (equipped ? _radioSelectedChecked : _radioSelectedUnchecked)
                    : (equipped ? _radioNormalChecked : _radioNormalUnchecked);
            }

            var caption = UIHelper.Get<TMP_Text>(row.Find("element/Caption/textUnder/text"));
            if (caption != null)
                caption.color = selected ? _colorSelected : _colorNormal;
        }

        ResetScroll();

        var item = SelectedItem;
        bool selectedEquipped = item != null && item.Id == _equippedId;
        UpdateDescription();
        UIHelper.SetText(_header, selectedEquipped ? Loc.Get("menu.equipped", "EQUIPADO") : string.Empty);

        if (_image != null)
        {
            var frames = item != null ? GetCustomFrames(item) : null;
            if (frames != _frames)
            {
                _frames = frames;
                _frame = 0;
                _frameTimer = 0;
            }

            bool custom = _frames != null && _frames.Count > 0;

            // Sin imagen propia: la calavera del juego
            _image.enabled = !custom;
            if (!custom)
                _image.sprite = selectedEquipped ? GetEquippedSprite() ?? _defaultSprite : _defaultSprite;

            ShowCustom(custom ? _frames[0] : null, custom ? GetFrameSprite(item) : null);
        }

        FitDescriptionToFrame();
    }

    // ---------- Desplazamiento de la descripcion ----------

    private void ResetScroll()
    {
        _scrollPos = 0;
        ApplyScroll();
    }

    /// <summary>Cuanto se puede bajar (0 si el texto cabe entero)</summary>
    private float MaxScroll()
    {
        if (_scrollContent == null || _scrollViewport == null)
            return 0;
        return Mathf.Max(0, TextHeight() - _scrollViewport.rect.height);
    }

    /// <summary>
    /// Alto del texto en las medidas del recuadro. El contenedor del juego dice 0
    /// (el texto esta escalado dentro), asi que se mide el texto mismo
    /// </summary>
    private float TextHeight()
    {
        if (_descriptionText == null)
            return _scrollContent.rect.height;
        float height = _descriptionText.textBounds.size.y;
        if (height <= 0 || height > 100000 || string.IsNullOrEmpty(_descriptionText.text))
            return 0;
        float scale = _scrollViewport.lossyScale.y;
        return scale > 0 ? height * _descriptionText.transform.lossyScale.y / scale : height;
    }

    /// <summary>
    /// Si el marco es alto y sube hasta la descripcion, el recuadro del texto se acorta
    /// para que el texto no lo tape (lo que no quepa se baja con I/K)
    /// </summary>
    private void FitDescriptionToFrame()
    {
        if (_scrollViewport == null || _descriptionArea == null)
            return;

        float bottom = 0;
        if (_customFrame != null && _customFrame.gameObject.activeInHierarchy)
        {
            var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
            _customFrame.rectTransform.GetWorldCorners(corners);
            float frameTop = _descriptionArea.InverseTransformPoint(corners[1]).y;
            float areaBottom = _descriptionArea.rect.yMin;
            bottom = Mathf.Max(0, frameTop + FRAME_MARGIN - areaBottom);
            bottom = Mathf.Min(bottom, _descriptionArea.rect.height * 0.75f);
        }

        var min = _scrollViewport.offsetMin;
        if (!Mathf.Approximately(min.y, bottom))
            _scrollViewport.offsetMin = new Vector2(min.x, bottom);
        ApplyScroll();
    }

    /// <summary>Mueve la descripcion (axis: +1 arriba, -1 abajo). Llamar cada frame con la ventana abierta</summary>
    public void Scroll(float axis, float deltaTime)
    {
        if (_scrollContent == null)
            return;

        float max = MaxScroll();
        float pos = Mathf.Clamp(_scrollPos - axis * SCROLL_SPEED * deltaTime, 0, max);
        bool hintChanged = _scrollHint != null && _scrollHint.activeSelf != (max > 1);

        // Solo se toca la interfaz si algo cambio (moverla cada frame obliga a redibujar)
        if (pos == _scrollPos && !hintChanged)
            return;

        _scrollPos = pos;
        ApplyScroll();
    }

    private void ApplyScroll()
    {
        if (_scrollContent != null)
        {
            var pos = _scrollContent.anchoredPosition;
            _scrollContent.anchoredPosition = new Vector2(pos.x, Mathf.Round(_scrollPos));
        }

        // Los iconos de I/K y la barra solo se ven si el texto no cabe
        if (_scrollHint != null)
        {
            bool show = MaxScroll() > 1;
            if (_scrollHint.activeSelf != show)
                _scrollHint.SetActive(show);
        }
    }

    /// <summary>Muestra un aviso arriba de la imagen (se quita al moverse por la lista)</summary>
    public void ShowNotice(string text)
    {
        UIHelper.SetText(_header, text);
    }

    /// <summary>Avanza la animacion de la imagen grande (llamar cada frame con la ventana abierta)</summary>
    public void Animate(float deltaTime)
    {
        if (_image == null || _frames == null || _frames.Count < 2)
            return;

        // El cuadro se calcula con el tiempo total, asi cada cuadro dura exactamente lo mismo
        // (antes se reiniciaba el contador y unos cuadros duraban mas que otros)
        float fps = SelectedItem != null && SelectedItem.Fps > 0 ? SelectedItem.Fps : 10;
        _frameTimer += deltaTime;

        int frame = (int)(_frameTimer * fps) % _frames.Count;
        if (frame == _frame)
            return;

        _frame = frame;
        if (_customHeart != null)
            _customHeart.sprite = _frames[_frame];
    }

    /// <summary>
    /// Imagen grande propia (opcional), en la carpeta del objeto:
    /// heart.png para una imagen fija,
    /// heart_sheet.png para una animacion en una sola hoja (cuadros de izquierda a derecha y de arriba a abajo),
    /// o heart_0.png, heart_1.png, heart_2.png... para una animacion en archivos separados
    /// </summary>
    private List<Sprite> GetCustomFrames(HeartInfo item)
    {
        string folder = item.Folder;
        if (_customFrames.TryGetValue(folder, out var cached))
            return cached;

        var frames = new List<Sprite>();
        var files = Main.WeaponHearts.FileHandler;

        if (files.LoadDataAsSprite($"{folder}/heart.png", out Sprite single))
        {
            frames.Add(single);
        }
        else if (files.LoadDataAsSprite($"{folder}/heart_sheet.png", out Sprite whole))
        {
            LoadSheet(item, whole, frames);
        }
        else
        {
            for (int i = 0; i < 200 && files.LoadDataAsSprite($"{folder}/heart_{i}.png", out Sprite frame); i++)
                frames.Add(frame);
        }

        var result = frames.Count > 0 ? frames : null;
        _customFrames[folder] = result;
        return result;
    }

    /// <summary>Olvida las imagenes cargadas, para ver los cambios al volver a abrir la ventana</summary>
    public void ClearCache()
    {
        _customFrames.Clear();
        _customIcons.Clear();
        _frameSprites.Clear();
        _frames = null;
    }

    // ---------- Imagen propia con marco ----------

    private static Image CreateChildImage(Transform parent, string name)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        var image = obj.AddComponent<Image>();
        image.raycastTarget = false;
        var rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0);
        rect.pivot = new Vector2(0.5f, 0);
        obj.SetActive(false);
        return image;
    }

    /// <summary>
    /// Muestra el corazon (y el marco si hay) a escala x3, pegados al borde de abajo del recuadro.
    /// El corazon va centrado dentro del marco
    /// </summary>
    private void ShowCustom(Sprite heart, Sprite frame)
    {
        if (_customHeart == null)
            return;

        _customHeart.gameObject.SetActive(heart != null);
        _customFrame.gameObject.SetActive(heart != null && frame != null);
        if (heart == null)
            return;

        var config = Main.WeaponHearts.Config;
        float heartScale = config != null && config.HeartScale > 0 ? config.HeartScale : PIXEL_SCALE;
        float frameScale = config != null && config.FrameScale > 0 ? config.FrameScale : PIXEL_SCALE;
        float bottom = config != null ? config.BottomMargin : 0;

        var heartSize = heart.rect.size * heartScale;
        _customHeart.sprite = heart;
        _customHeart.rectTransform.sizeDelta = heartSize;

        if (frame != null)
        {
            var frameSize = frame.rect.size * frameScale;
            _customFrame.sprite = frame;
            _customFrame.rectTransform.sizeDelta = frameSize;
            _customFrame.rectTransform.anchoredPosition = new Vector2(0, bottom);

            // Corazon centrado dentro del marco (redondeado a pixeles de pantalla)
            float offsetY = Mathf.Round((frameSize.y - heartSize.y) / 2);
            float offsetX = Mathf.Round((frameSize.x - heartSize.x) / 2) - (frameSize.x - heartSize.x) / 2;
            _customHeart.rectTransform.anchoredPosition = new Vector2(offsetX, bottom + offsetY);
        }
        else
        {
            _customHeart.rectTransform.anchoredPosition = new Vector2(0, bottom);
        }
    }

    /// <summary>Marco de fondo (opcional): marco.png en la carpeta del objeto o, para todos, en Modding\data\Weapon Hearts\</summary>
    private Sprite GetFrameSprite(HeartInfo item)
    {
        if (_frameSprites.TryGetValue(item.Folder, out var cached))
            return cached;

        var files = Main.WeaponHearts.FileHandler;
        if (!files.LoadDataAsSprite($"{item.Folder}/marco.png", out Sprite frame))
        {
            if (!_frameSprites.TryGetValue("", out frame))
            {
                files.LoadDataAsSprite("marco.png", out frame);
                _frameSprites[""] = frame;
            }
        }

        _frameSprites[item.Folder] = frame;
        return frame;
    }

    /// <summary>Corta la hoja de sprites en cuadros, revisando antes que las medidas cuadren</summary>
    private static void LoadSheet(HeartInfo item, Sprite whole, List<Sprite> frames)
    {
        string file = $"{item.Folder}/heart_sheet.png";
        int width = (int)whole.rect.width, height = (int)whole.rect.height;
        int frameWidth = item.FrameWidth, frameHeight = item.FrameHeight;

        if (frameWidth <= 0 || frameHeight <= 0 || width % frameWidth != 0 || height % frameHeight != 0)
        {
            ModLog.Error($"{file} mide {width}x{height}, que no se puede dividir en cuadros de {frameWidth}x{frameHeight}. " +
                $"Revisa FrameWidth y FrameHeight en {item.Folder}/info.json");
            return;
        }

        try
        {
            if (!Main.WeaponHearts.FileHandler.LoadDataAsFixedSpritesheet(file, new Vector2(frameWidth, frameHeight), out Sprite[] sheet))
                return;

            int count = item.Frames > 0 ? Mathf.Min(item.Frames, sheet.Length) : sheet.Length;
            for (int i = 0; i < count; i++)
                frames.Add(sheet[i]);
        }
        catch (System.Exception e)
        {
            ModLog.Error($"No se pudo cortar {file}: {e.Message}");
        }
    }

    /// <summary>Icono propio de la lista (opcional): icon.png en la carpeta del objeto</summary>
    private Sprite GetCustomIcon(HeartInfo item)
    {
        if (_customIcons.TryGetValue(item.Folder, out var cached))
            return cached;

        Main.WeaponHearts.FileHandler.LoadDataAsSprite($"{item.Folder}/icon.png", out Sprite icon);
        _customIcons[item.Folder] = icon;
        return icon;
    }

    /// <summary>
    /// Imagen cuando el objeto esta equipado: la calavera de un nivel de retribucion mas alto
    /// </summary>
    private Sprite GetEquippedSprite()
    {
        if (_searchedEquippedSprite)
            return _equippedSprite;
        _searchedEquippedSprite = true;

        int best = 0;
        foreach (var sprite in Resources.FindObjectsOfTypeAll<Sprite>())
        {
            const string prefix = "new-game-plus-level-";
            if (sprite == null || !sprite.name.StartsWith(prefix))
                continue;

            if (int.TryParse(sprite.name.Substring(prefix.Length), out int level) && level > best)
            {
                best = level;
                _equippedSprite = sprite;
            }
        }
        return _equippedSprite;
    }

    private static void SetActive(Transform transform, bool active)
    {
        if (transform != null && transform.gameObject.activeSelf != active)
            transform.gameObject.SetActive(active);
    }
}
