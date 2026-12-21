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

    private readonly List<GameObject> _rows = new();
    private List<HeartInfo> _items = new();
    private int _selected;
    private string _equippedId;

    public int Count => _items.Count;
    public HeartInfo SelectedItem => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    public HeartsList(Transform window)
    {
        _content = window.Find("LeftSide/Chalenges list/Content");
        _description = window.Find("RightSide/Description")?.gameObject;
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

            UIHelper.SetText(row.transform.Find("element/Caption")?.gameObject, Loc.Get($"{items[i].Id}.name", string.IsNullOrEmpty(items[i].Name) ? items[i].Id : items[i].Name));

            var icon = GetCustomIcon(items[i].Id);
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

        var item = SelectedItem;
        bool selectedEquipped = item != null && item.Id == _equippedId;
        UIHelper.SetText(_description, item != null ? Loc.Get($"{item.Id}.desc", item.Description) : string.Empty);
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

            ShowCustom(custom ? _frames[0] : null, custom ? GetFrameSprite(item.Id) : null);
        }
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
    /// Imagen grande propia (opcional), en Modding\data\Weapon Hearts\images\:
    /// ID.png para una imagen fija,
    /// ID_sheet.png para una animacion en una sola hoja (cuadros de izquierda a derecha y de arriba a abajo),
    /// o ID_0.png, ID_1.png, ID_2.png... para una animacion en archivos separados
    /// </summary>
    private List<Sprite> GetCustomFrames(HeartInfo item)
    {
        string id = item.Id;
        if (_customFrames.TryGetValue(id, out var cached))
            return cached;

        var frames = new List<Sprite>();
        var files = Main.WeaponHearts.FileHandler;

        if (files.LoadDataAsSprite($"images/{id}.png", out Sprite single))
        {
            frames.Add(single);
        }
        else if (files.LoadDataAsSprite($"images/{id}_sheet.png", out Sprite whole))
        {
            LoadSheet(item, whole, frames);
        }
        else
        {
            for (int i = 0; i < 200 && files.LoadDataAsSprite($"images/{id}_{i}.png", out Sprite frame); i++)
                frames.Add(frame);
        }

        var result = frames.Count > 0 ? frames : null;
        _customFrames[id] = result;
        return result;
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

    /// <summary>Marco de fondo (opcional): images\ID_marco.png o, para todos, images\marco.png</summary>
    private Sprite GetFrameSprite(string id)
    {
        if (_frameSprites.TryGetValue(id, out var cached))
            return cached;

        var files = Main.WeaponHearts.FileHandler;
        if (!files.LoadDataAsSprite($"images/{id}_marco.png", out Sprite frame))
        {
            if (!_frameSprites.TryGetValue("", out frame))
            {
                files.LoadDataAsSprite("images/marco.png", out frame);
                _frameSprites[""] = frame;
            }
        }

        _frameSprites[id] = frame;
        return frame;
    }

    /// <summary>Corta la hoja de sprites en cuadros, revisando antes que las medidas cuadren</summary>
    private static void LoadSheet(HeartInfo item, Sprite whole, List<Sprite> frames)
    {
        string file = $"{item.Id}_sheet.png";
        int width = (int)whole.rect.width, height = (int)whole.rect.height;
        int frameWidth = item.FrameWidth, frameHeight = item.FrameHeight;

        if (frameWidth <= 0 || frameHeight <= 0 || width % frameWidth != 0 || height % frameHeight != 0)
        {
            ModLog.Error($"{file} mide {width}x{height}, que no se puede dividir en cuadros de {frameWidth}x{frameHeight}. " +
                $"Revisa FrameWidth y FrameHeight de {item.Id} en hearts.json");
            return;
        }

        try
        {
            if (!Main.WeaponHearts.FileHandler.LoadDataAsFixedSpritesheet($"images/{file}", new Vector2(frameWidth, frameHeight), out Sprite[] sheet))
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

    /// <summary>Icono propio de la lista (opcional): images\ID_icon.png</summary>
    private Sprite GetCustomIcon(string id)
    {
        if (_customIcons.TryGetValue(id, out var cached))
            return cached;

        Main.WeaponHearts.FileHandler.LoadDataAsSprite($"images/{id}_icon.png", out Sprite icon);
        _customIcons[id] = icon;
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
