using BlasII.ModdingAPI;
using BlasII.ModdingAPI.Files;
using Il2CppTGK.Game;
using Il2CppTGK.Game.Components.Interactables;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BlasII.WeaponHearts.World;

/// <summary>
/// Opciones de la figura del reclinatorio (Modding\data\Weapon Hearts\_PrieDieu\info.json)
/// </summary>
internal class PrieDieuFigureInfo
{
    /// <summary>Velocidad de la animacion normal (cuadros por segundo), si la imagen es figure_sheet.png</summary>
    public float Fps { get; set; } = 8;

    /// <summary>Ancho de cada cuadro de las hojas (figure_sheet.png y figure_appear_sheet.png)</summary>
    public int FrameWidth { get; set; } = 128;

    /// <summary>Alto de cada cuadro de las hojas</summary>
    public int FrameHeight { get; set; } = 240;

    /// <summary>Cuantos cuadros usar de la hoja normal (0 = todos)</summary>
    public int Frames { get; set; } = 0;

    /// <summary>Velocidad de la animacion de aparecer (cuadros por segundo)</summary>
    public float AppearFps { get; set; } = 10;

    /// <summary>
    /// Sin OnlyWhenKneeling: la figura aparece la primera vez que el jugador se acerca a menos de
    /// esta distancia (pixeles del juego) en cada zona
    /// </summary>
    public float AppearDistance { get; set; } = 160;

    /// <summary>Desplazamiento en pixeles del juego desde el pie del reclinatorio (positivo = derecha / arriba)</summary>
    public float OffsetX { get; set; } = 0;
    public float OffsetY { get; set; } = 0;

    /// <summary>
    /// Capa de dibujado. Ojo: en este juego los nombres estan al reves:
    /// "After Player" se dibuja DETRAS del jugador y "Before Player" DELANTE.
    /// El reclinatorio esta en "After Player" con orden 0 (y su sombra con -1)
    /// </summary>
    public string SortingLayer { get; set; } = "After Player";

    /// <summary>Orden dentro de la capa (mas alto = mas adelante). -2 = detras del reclinatorio y su sombra</summary>
    public int SortingOrder { get; set; } = -2;

    /// <summary>Cuanto sube y baja la figura, en pixeles del juego (0 = quieta)</summary>
    public float BobAmplitude { get; set; } = 4;

    /// <summary>Segundos que tarda en subir y volver a bajar</summary>
    public float BobPeriod { get; set; } = 3;

    /// <summary>true = solo aparece mientras el jugador esta arrodillado (y desaparece al levantarse)</summary>
    public bool OnlyWhenKneeling { get; set; } = false;

    /// <summary>Duracion del fundido en segundos (se usa si no hay animacion de aparecer)</summary>
    public float FadeTime { get; set; } = 0.5f;
}

/// <summary>
/// Figura propia detras de cada reclinatorio. Las imagenes van en Modding\data\Weapon Hearts\_PrieDieu\:
///   figure.png (fija) o figure_sheet.png (animada) = la de todos los niveles
///   figure_level1.png / figure_level1_sheet.png (y level2, level3) = solo para ese nivel del reclinatorio (opcional)
///   figure_appear_sheet.png = animacion de aparecer, se reproduce una vez antes de la normal (opcional)
///   figure_level1_appear_sheet.png (y level2, level3) = la de aparecer solo para ese nivel (opcional)
/// Al desaparecer (levantarse del reclinatorio) la animacion de aparecer se reproduce al reves.
/// Se dibuja a la misma escala que el juego (32 pixeles por unidad) con el pie de la imagen en el suelo
/// </summary>
internal static class PrieDieuFigure
{
    private const string FOLDER = "_PrieDieu";
    private const string OBJECT_NAME = "WH_PrieDieuFigure";
    private const float PIXELS_PER_UNIT = 32;

    // Se busca el reclinatorio unas cuantas veces despues de cargar la escena (los objetos pueden aparecer tarde)
    private const int SEARCH_TRIES = 5;
    private const float SEARCH_INTERVAL = 1f;

    private const int MAX_LEVEL = 3;

    /// <summary>Cada cuanto se revisa el nivel del reclinatorio y la distancia del jugador (segundos)</summary>
    private const float CHECK_INTERVAL = 0.2f;

    private static PrieDieuFigureInfo _info;

    /// <summary>Cuadros normales y de aparecer por nivel del reclinatorio (0 = por defecto)</summary>
    private static readonly Dictionary<int, List<Sprite>> _loopByLevel = new();
    private static readonly Dictionary<int, List<Sprite>> _appearByLevel = new();
    private static bool _loaded;

    private enum State { Hidden, Appearing, Shown, Disappearing }

    private class Figure
    {
        public SpriteRenderer Renderer;
        public Transform PrieDieu;
        public int Level = -1;
        public List<Sprite> Loop;
        public List<Sprite> Appear;
        public State State = State.Hidden;
        public float StateTime;
        public float Alpha;
        public bool SeenThisScene;
    }

    private static readonly List<Figure> _figures = new();
    private static int _searchesLeft;
    private static float _searchTimer;
    private static float _checkLeft;
    private static float _loopTime;
    private static float _bobTime;

    public static void OnSceneLoaded()
    {
        // Se releen los archivos en cada escena, para ver los cambios sin reiniciar el juego
        _loaded = false;
        _figures.Clear();
        _searchesLeft = SEARCH_TRIES;
        _searchTimer = 0;
    }

    public static void Update()
    {
        if (_searchesLeft > 0)
        {
            _searchTimer -= Time.unscaledDeltaTime;
            if (_searchTimer <= 0)
            {
                _searchTimer = SEARCH_INTERVAL;
                _searchesLeft--;
                AttachToPrieDieus();
            }
        }

        if (_figures.Count == 0)
            return;

        _loopTime += Time.deltaTime;
        _bobTime += Time.deltaTime;

        _checkLeft -= Time.unscaledDeltaTime;
        bool check = _checkLeft <= 0;
        if (check)
            _checkLeft = CHECK_INTERVAL;

        float bob = BobPixels();
        foreach (var figure in _figures)
        {
            if (figure.Renderer == null || figure.PrieDieu == null)
                continue;

            if (check)
            {
                UpdateLevel(figure);
                UpdateTarget(figure);
            }
            UpdateFigure(figure, bob);
        }
    }

    // ---------- Crear la figura ----------

    private static void AttachToPrieDieus()
    {
        if (!LoadFiles())
        {
            _searchesLeft = 0;
            return;
        }

        foreach (var prieDieu in Resources.FindObjectsOfTypeAll<PrieuDieuInteractable>())
        {
            if (prieDieu == null || !prieDieu.gameObject.scene.IsValid())
                continue;

            var parent = prieDieu.transform;
            var existing = parent.Find(OBJECT_NAME);
            if (existing != null)
            {
                // Ya tenia figura (por ejemplo, de otra parte de la escena cargada antes)
                var old = existing.GetComponent<SpriteRenderer>();
                if (old != null && !_figures.Exists(f => f.Renderer == old))
                    _figures.Add(NewFigure(old, parent));
                continue;
            }

            var obj = new GameObject(OBJECT_NAME);
            obj.transform.SetParent(parent, false);

            var renderer = obj.AddComponent<SpriteRenderer>();
            renderer.sortingLayerName = _info.SortingLayer;
            renderer.sortingOrder = _info.SortingOrder;
            _figures.Add(NewFigure(renderer, parent));

            ModLog.Info($"Figura añadida al reclinatorio {prieDieu.name}");
        }
    }

    private static Figure NewFigure(SpriteRenderer renderer, Transform prieDieu)
    {
        var figure = new Figure { Renderer = renderer, PrieDieu = prieDieu };
        UpdateLevel(figure);

        // Sin animacion de aparecer ni condicion para aparecer: se ve desde el principio
        bool startsShown = !_info.OnlyWhenKneeling && figure.Appear == null;
        figure.State = startsShown ? State.Shown : State.Hidden;
        figure.Alpha = startsShown ? 1 : 0;
        renderer.enabled = startsShown;
        renderer.color = new Color(1, 1, 1, figure.Alpha);
        return figure;
    }

    // ---------- Nivel del reclinatorio ----------

    /// <summary>El reclinatorio tiene un hijo Level1, Level2 o Level3 encendido segun sus mejoras</summary>
    private static int GetLevel(Transform prieDieu)
    {
        for (int level = MAX_LEVEL; level >= 1; level--)
        {
            var child = prieDieu.Find("Level" + level);
            if (child != null && child.gameObject.activeSelf)
                return level;
        }
        return 0;
    }

    /// <summary>Usa las imagenes del nivel si existen; si no, las de por defecto</summary>
    private static void UpdateLevel(Figure figure)
    {
        int level = GetLevel(figure.PrieDieu);
        if (level == figure.Level)
            return;

        figure.Level = level;
        figure.Loop = _loopByLevel.TryGetValue(level, out var loop) ? loop : _loopByLevel[0];
        figure.Appear = _appearByLevel.TryGetValue(level, out var appear) ? appear
            : _appearByLevel.TryGetValue(0, out appear) ? appear : null;
    }

    // ---------- Aparecer y desaparecer ----------

    /// <summary>Decide si la figura debe verse y empieza a aparecer o desaparecer</summary>
    private static void UpdateTarget(Figure figure)
    {
        bool visible;
        if (_info.OnlyWhenKneeling)
        {
            visible = Main.WeaponHearts.Menu.IsKneeling;
        }
        else if (figure.Appear == null)
        {
            // Sin animacion de aparecer: siempre visible
            visible = true;
        }
        else
        {
            // Aparece la primera vez que el jugador se acerca, y ya se queda en esa zona
            if (!figure.SeenThisScene && IsPlayerNear(figure.PrieDieu))
                figure.SeenThisScene = true;
            visible = figure.SeenThisScene;
        }

        if (visible && (figure.State == State.Hidden || figure.State == State.Disappearing))
            SetState(figure, State.Appearing);
        else if (!visible && (figure.State == State.Shown || figure.State == State.Appearing))
            SetState(figure, State.Disappearing);
    }

    private static bool IsPlayerNear(Transform prieDieu)
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        if (player == null)
            return false;

        float distance = Vector2.Distance(player.transform.position, prieDieu.position) * PIXELS_PER_UNIT;
        return distance <= _info.AppearDistance;
    }

    private static void SetState(Figure figure, State state)
    {
        // Si se interrumpe a la mitad, la animacion contraria sigue desde el mismo cuadro
        float progress = AnimationProgress(figure);
        figure.State = state;
        figure.StateTime = 0;

        if (figure.Appear != null && (state == State.Appearing || state == State.Disappearing))
        {
            float duration = figure.Appear.Count / Mathf.Max(_info.AppearFps, 0.01f);
            figure.StateTime = (state == State.Appearing ? progress : 1 - progress) * duration;
        }
    }

    /// <summary>0 = escondida, 1 = completamente aparecida</summary>
    private static float AnimationProgress(Figure figure)
    {
        if (figure.Appear == null)
            return figure.Alpha;

        float duration = figure.Appear.Count / Mathf.Max(_info.AppearFps, 0.01f);
        float t = Mathf.Clamp01(figure.StateTime / duration);
        return figure.State switch
        {
            State.Hidden => 0,
            State.Shown => 1,
            State.Appearing => t,
            _ => 1 - t,
        };
    }

    // ---------- Dibujar ----------

    private static void UpdateFigure(Figure figure, float bob)
    {
        var renderer = figure.Renderer;
        figure.StateTime += Time.deltaTime;

        Sprite sprite = null;
        switch (figure.State)
        {
            case State.Hidden:
                if (renderer.enabled)
                    renderer.enabled = false;
                return;

            case State.Shown:
                sprite = LoopFrame(figure);
                SetAlpha(figure, 1);
                break;

            case State.Appearing:
            case State.Disappearing:
                bool appearing = figure.State == State.Appearing;
                if (figure.Appear != null)
                {
                    // Animacion de aparecer (al reves para desaparecer)
                    int count = figure.Appear.Count;
                    int index = (int)(figure.StateTime * Mathf.Max(_info.AppearFps, 0.01f));
                    if (index >= count)
                    {
                        figure.State = appearing ? State.Shown : State.Hidden;
                        if (!appearing)
                        {
                            renderer.enabled = false;
                            return;
                        }
                        sprite = LoopFrame(figure);
                    }
                    else
                    {
                        sprite = figure.Appear[appearing ? index : count - 1 - index];
                    }
                    SetAlpha(figure, 1);
                }
                else
                {
                    // Sin animacion: fundido
                    float step = _info.FadeTime > 0 ? Time.deltaTime / _info.FadeTime : 1;
                    float alpha = Mathf.MoveTowards(figure.Alpha, appearing ? 1 : 0, step);
                    SetAlpha(figure, alpha);
                    sprite = LoopFrame(figure);
                    if (alpha == (appearing ? 1 : 0))
                    {
                        figure.State = appearing ? State.Shown : State.Hidden;
                        if (!appearing)
                        {
                            renderer.enabled = false;
                            return;
                        }
                    }
                }
                break;
        }

        if (!renderer.enabled)
            renderer.enabled = true;
        if (sprite != null && renderer.sprite != sprite)
            renderer.sprite = sprite;

        // Subir y bajar solo con la animacion normal (la de aparecer se ve tal cual)
        float offset = figure.State == State.Shown ? bob : 0;
        var position = new Vector3(_info.OffsetX / PIXELS_PER_UNIT, (_info.OffsetY + offset) / PIXELS_PER_UNIT, 0);
        if (renderer.transform.localPosition != position)
            renderer.transform.localPosition = position;
    }

    private static Sprite LoopFrame(Figure figure)
    {
        var frames = figure.Loop;
        if (frames == null || frames.Count == 0)
            return null;
        int index = (int)(_loopTime * Mathf.Max(_info.Fps, 0.01f)) % frames.Count;
        return frames[index];
    }

    private static void SetAlpha(Figure figure, float alpha)
    {
        if (figure.Alpha == alpha)
            return;
        figure.Alpha = alpha;
        figure.Renderer.color = new Color(1, 1, 1, alpha);
    }

    /// <summary>Sube y baja suavemente, de pixel en pixel (como el resto del juego)</summary>
    private static float BobPixels()
    {
        if (_info.BobAmplitude == 0 || _info.BobPeriod <= 0)
            return 0;
        return Mathf.Round(Mathf.Sin(_bobTime * 2 * Mathf.PI / _info.BobPeriod) * _info.BobAmplitude);
    }

    // ---------- Archivos ----------

    /// <summary>
    /// Lee info.json y las imagenes. Devuelve false si no hay imagen por defecto (entonces no se pone figura)
    /// </summary>
    private static bool LoadFiles()
    {
        if (_loaded)
            return _loopByLevel.ContainsKey(0);
        _loaded = true;
        _loopByLevel.Clear();
        _appearByLevel.Clear();

        _info = new PrieDieuFigureInfo();
        string folder = Path.Combine(Main.WeaponHearts.FileHandler.ModdingFolder, "data", Main.WeaponHearts.Name, FOLDER);
        string infoPath = Path.Combine(folder, "info.json");
        if (File.Exists(infoPath))
        {
            try { JsonConvert.PopulateObject(File.ReadAllText(infoPath), _info); }
            catch (System.Exception e) { ModLog.Error($"Error leyendo {FOLDER}/info.json: {e.Message}"); }
        }

        var defaultLoop = LoadFrames("figure", _info.Frames);
        if (defaultLoop == null)
            return false;
        _loopByLevel[0] = defaultLoop;

        var defaultAppear = LoadFrames("figure_appear", 0);
        if (defaultAppear != null)
            _appearByLevel[0] = defaultAppear;

        for (int level = 1; level <= MAX_LEVEL; level++)
        {
            var loop = LoadFrames($"figure_level{level}", _info.Frames);
            if (loop != null)
                _loopByLevel[level] = loop;

            var appear = LoadFrames($"figure_level{level}_appear", 0);
            if (appear != null)
                _appearByLevel[level] = appear;
        }
        return true;
    }

    /// <summary>NOMBRE.png (fija) o NOMBRE_sheet.png (animada). Devuelve null si no existe ninguna</summary>
    private static List<Sprite> LoadFrames(string name, int maxFrames)
    {
        var options = new SpriteImportOptions
        {
            PixelsPerUnit = (int)PIXELS_PER_UNIT,
            Pivot = new Vector2(0.5f, 0), // pie de la imagen, centrado
        };

        var frames = new List<Sprite>();
        var files = Main.WeaponHearts.FileHandler;
        string sheetFile = $"{FOLDER}/{name}_sheet.png";

        if (files.LoadDataAsSprite($"{FOLDER}/{name}.png", out Sprite single, options))
        {
            frames.Add(single);
        }
        else if (files.LoadDataAsSprite(sheetFile, out Sprite whole))
        {
            int w = (int)whole.rect.width, h = (int)whole.rect.height;
            if (_info.FrameWidth <= 0 || _info.FrameHeight <= 0 || w % _info.FrameWidth != 0 || h % _info.FrameHeight != 0)
            {
                ModLog.Error($"{sheetFile} mide {w}x{h}, que no se puede dividir en cuadros de " +
                    $"{_info.FrameWidth}x{_info.FrameHeight}. Revisa FrameWidth y FrameHeight en {FOLDER}/info.json");
            }
            else
            {
                try
                {
                    if (files.LoadDataAsFixedSpritesheet(sheetFile, new Vector2(_info.FrameWidth, _info.FrameHeight), out Sprite[] sheet, options))
                    {
                        int count = maxFrames > 0 ? Mathf.Min(maxFrames, sheet.Length) : sheet.Length;
                        for (int i = 0; i < count; i++)
                            frames.Add(sheet[i]);
                    }
                }
                catch (System.Exception e)
                {
                    ModLog.Error($"No se pudo cortar {sheetFile}: {e.Message}");
                }
            }
        }

        return frames.Count > 0 ? frames : null;
    }
}
