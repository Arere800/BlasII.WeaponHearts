using BlasII.ModdingAPI;
using BlasII.ModdingAPI.Files;
using Il2CppLightbug.Kinematic2D.Core;
using Il2CppLightbug.Kinematic2D.Implementation;
using Il2CppTGK.Game;
using Il2CppTGK.Game.Components;
using Il2CppTGK.Game.Components.Attack;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BlasII.WeaponHearts.Effects;

/// <summary>
/// RootsWave (Mea Culpa): en vez de entrar al Pacto Culposo, el penitente clava raices en el suelo
/// y sale una hilera de erupciones de raices hacia donde mira, hasta una pared o un borde.
///
/// Todo es del mod, asi funciona en cualquier sala:
/// - Dibujo: Modding\data\Weapon Hearts\_Roots\roots_sheet.png (+ info.json)
/// - Golpe: una copia de una caja de golpe de Mea Culpa, puesta dentro de las armas del penitente
///   (ahi el juego la reconoce como un ataque del jugador) y movida a donde sale cada raiz.
/// El penitente se queda quieto hasta que termina la hilera.
/// </summary>
internal static class RootsWave
{
    public static bool Enabled;

    /// <summary>PRUEBAS: la barra del pacto se llena sola al terminar cada uso</summary>
    public static bool FastFill;

    private const string FOLDER = "_Roots";
    private const float PIXELS_PER_UNIT = 32;
    private const string WEAPON_PATH = "TPO/graphic/weapon/meaculpa_attacks(Clone)";
    // Caja de golpe que se copia: el final de 4 golpes de Mea Culpa (o, si no esta, el segundo golpe)
    private static readonly string[] HIT_SOURCES = { "m01/stand_sword_attack_Finisher", "m01/stand_sword_attack_2" };

    private const float FIRST_DISTANCE = 2.5f;  // primera erupcion, delante del penitente
    private const float STEP = 1.5f;            // distancia entre erupciones
    private const float INTERVAL = 0.2f;        // tiempo entre erupciones
    private const int MAX_ERUPTIONS = 16;
    private const float END_DELAY = 0.3f;       // quieto un poco despues de la ultima
    private const float MAX_STEP_HEIGHT = 1.5f; // mas desnivel que esto = pared o escalon (deja pasar rampas)
    // Seguro: nunca se deja al penitente bloqueado mas que esto (en tiempo real, aunque el juego se pause o muera)
    private const float MAX_LOCK_TIME = 7f;
    private static float _lockStart;
    // Cuadros de la animacion en los que las raices golpean (cuando estan fuera)
    private const int HIT_FIRST_FRAME = 2;
    private const int HIT_LAST_FRAME = 8;

    // El pacto se deja terminar su animacion de activacion antes de cortarlo
    // (si se corta al instante, sus efectos de inicio llegan despues del final y se quedan puestos)
    private const float PACT_CUT_DELAY = 0.6f;

    private class RootsInfo
    {
        public float Fps { get; set; } = 16;
        public int FrameWidth { get; set; } = 180;
        public int FrameHeight { get; set; } = 180;
        public int GroundOffset { get; set; } = 8;
    }

    private static List<Sprite> _frames;
    private static RootsInfo _info;
    private static bool _loaded;

    private class Eruption
    {
        public GameObject Obj;
        public SpriteRenderer Renderer;
        public GameObject Hit;
        public float Time;
        public int Frame = -1;
    }
    private static readonly List<Eruption> _alive = new();

    private static bool _wasPact;
    private static float _cutLeft = -1;
    private static bool _running;
    private static float _timer;
    private static int _count;
    private static float _facing;
    private static Vector2 _next;
    private static bool _finished;
    private static float _endTimer;

    private static CharacterMotor2D _motor;
    private static int _playerId;
    private static bool _needFill = true;
    private static bool _loggedOwner;
    private static MeaCulpaBerserkModeFiller _filler;

    public static void Update()
    {
        UpdateAlive();
        KneelAnimation.Update();

        var pact = MeaCulpaPact.Pact;
        bool pactActive = MeaCulpaPact.PactActive;

        // El pacto acaba de empezar: despues de su animacion de activacion se cambia por la hilera de raices
        if (Enabled && pactActive && !_wasPact && !_running && _cutLeft < 0 && LoadFrames())
            _cutLeft = PACT_CUT_DELAY;

        if (_wasPact && !pactActive)
            _needFill = true;
        _wasPact = pactActive;

        if (_cutLeft >= 0)
        {
            _cutLeft -= Time.unscaledDeltaTime;
            HoldPlayer();
            if (_cutLeft < 0 && pact != null)
                TryStart();
        }

        if (FastFill && _needFill && !pactActive && !_running && _cutLeft < 0)
            FillBar();

        // El pacto sigue activo mientras salen las raices (asi cuentan los efectos "durante el pacto",
        // como PactDamageTaken) y termina junto con el ataque
        if (_running && pact != null && pactActive && pact.berserkModeTimeleft < 1f)
            pact.berserkModeTimeleft = 1f;

        if (_running)
            Tick();
    }

    // ---------- Dibujos ----------

    private static bool LoadFrames()
    {
        if (_loaded)
            return _frames != null && _frames.Count > 0;
        _loaded = true;

        _info = new RootsInfo();
        string folder = Path.Combine(Main.WeaponHearts.FileHandler.ModdingFolder, "data", Main.WeaponHearts.Name, FOLDER);
        string infoPath = Path.Combine(folder, "info.json");
        if (File.Exists(infoPath))
        {
            try { JsonConvert.PopulateObject(File.ReadAllText(infoPath), _info); }
            catch (System.Exception e) { ModLog.Error($"Error leyendo {FOLDER}/info.json: {e.Message}"); }
        }

        var options = new SpriteImportOptions
        {
            PixelsPerUnit = (int)PIXELS_PER_UNIT,
            Pivot = new Vector2(0.5f, _info.FrameHeight > 0 ? (float)_info.GroundOffset / _info.FrameHeight : 0),
        };

        string file = $"{FOLDER}/roots_sheet.png";
        try
        {
            if (Main.WeaponHearts.FileHandler.LoadDataAsFixedSpritesheet(file, new Vector2(_info.FrameWidth, _info.FrameHeight), out Sprite[] sheet, options))
                _frames = new List<Sprite>(sheet);
        }
        catch (System.Exception e)
        {
            ModLog.Error($"No se pudo cortar {file}: {e.Message}");
        }

        if (_frames == null || _frames.Count == 0)
        {
            ModLog.Error($"Raices: falta {file}; se usa el pacto normal");
            return false;
        }
        return true;
    }

    // ---------- Inicio ----------

    private static bool TryStart()
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        if (player == null)
            return false;

        var tpo = player.transform.Find("TPO");
        _facing = tpo != null && tpo.lossyScale.x < 0 ? -1 : 1;
        var pos = player.transform.position;
        _next = new Vector2(pos.x + FIRST_DISTANCE * _facing, pos.y);
        _count = 0;
        _timer = 0;
        _finished = false;
        _endTimer = 0;
        _running = true;
        _lockStart = Time.unscaledTime;
        SetPlayerLocked(true);
        if (KneelAnimation.Start())
            _timer = KneelAnimation.DOWN_TIME; // la primera raiz sale cuando ya esta arrodillado
        return true;
    }

    // ---------- Hilera ----------

    private static void Tick()
    {
        // Si el juego se detiene (muerte, pausa) el tiempo normal no avanza: se suelta al penitente igual
        if (Time.unscaledTime - _lockStart > MAX_LOCK_TIME)
        {
            Stop();
            return;
        }

        HoldPlayer();

        if (_finished)
        {
            // Cuando termina de salir la ultima raiz, se levanta; se suelta al terminar de levantarse
            bool rootsOut = _alive.Count > 0;
            if (!rootsOut && _endTimer == 0)
                KneelAnimation.GetUp();
            if (!rootsOut)
            {
                _endTimer += Time.deltaTime;
                if (_endTimer >= Mathf.Max(END_DELAY, KneelAnimation.Found ? KneelAnimation.UP_TIME : 0))
                    Stop();
            }
            return;
        }

        _timer -= Time.deltaTime;
        if (_timer > 0)
            return;
        _timer = INTERVAL;

        if (_count >= MAX_ERUPTIONS || !FindGround(_next, out float groundY))
        {
            if (_count == 0)
                LogGround(_next);
            _finished = true;
            return;
        }

        Spawn(new Vector2(_next.x, groundY));
        _count++;
        _next = new Vector2(_next.x + STEP * _facing, groundY);
    }

    private static void Spawn(Vector2 position)
    {
        var obj = new GameObject("WH_Roots");
        obj.transform.position = new Vector3(position.x, position.y, 0);
        obj.transform.localScale = new Vector3(_facing, 1, 1);

        var renderer = obj.AddComponent<SpriteRenderer>();
        renderer.sortingLayerName = "Before Player";
        renderer.sprite = _frames[0];

        _alive.Add(new Eruption
        {
            Obj = obj,
            Renderer = renderer,
            Hit = CreateHit(position),
            Time = Time.time,
        });
    }

    /// <summary>
    /// Copia una caja de golpe de Mea Culpa DENTRO de las armas del penitente (para que cuente como su ataque)
    /// y la pone donde sale la raiz. El penitente esta quieto, asi que no se mueve mientras dura.
    /// </summary>
    private static GameObject CreateHit(Vector2 position)
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        var weapon = player != null ? player.transform.Find(WEAPON_PATH) : null;
        Transform source = null;
        if (weapon != null)
        {
            foreach (string path in HIT_SOURCES)
            {
                source = weapon.Find(path);
                if (source != null)
                    break;
            }
        }
        if (source == null)
        {
            ModLog.Error("Raices: no se encontro la caja de golpe de Mea Culpa");
            return null;
        }

        var hit = Object.Instantiate(source.gameObject, weapon);
        hit.name = "WH_RootsHit";
        hit.transform.position = new Vector3(position.x, position.y, 0);

        // El ataque necesita saber de quien es (el juego se lo pone a sus ataques al empezar; a la copia no)
        var sourceInfo = source.GetComponent<AttackInfoComponent>();
        var info = hit.GetComponent<AttackInfoComponent>();
        if (sourceInfo != null && info != null)
        {
            info.SetOwner(sourceInfo.owner);
            info.ClearHits();
            if (!_loggedOwner)
            {
                _loggedOwner = true;
                ModLog.Info("Raices: golpe de " + (sourceInfo.owner != null ? sourceInfo.owner.ToString() : "nadie"));
            }
        }
        else
        {
            ModLog.Error("Raices: la caja de golpe no tiene AttackInfoComponent");
        }

        hit.SetActive(false);
        return hit;
    }

    private static void UpdateAlive()
    {
        if (_alive.Count == 0)
            return;
        float fps = _info != null && _info.Fps > 0 ? _info.Fps : 16;

        for (int i = _alive.Count - 1; i >= 0; i--)
        {
            var e = _alive[i];
            int frame = e.Obj == null ? int.MaxValue : Mathf.FloorToInt((Time.time - e.Time) * fps);
            if (frame >= _frames.Count)
            {
                if (e.Obj != null)
                    Object.Destroy(e.Obj);
                if (e.Hit != null)
                    Object.Destroy(e.Hit);
                _alive.RemoveAt(i);
                continue;
            }
            if (frame == e.Frame)
                continue;

            e.Frame = frame;
            e.Renderer.sprite = _frames[frame];

            // Las raices golpean solo mientras estan fuera
            if (e.Hit != null)
            {
                bool hitting = frame >= HIT_FIRST_FRAME && frame <= HIT_LAST_FRAME;
                if (e.Hit.activeSelf != hitting)
                {
                    e.Hit.SetActive(hitting);
                    if (hitting)
                        ActivateChildren(e.Hit.transform);
                }
            }
        }
    }

    /// <summary>Las partes de la caja de golpe vienen apagadas (el ataque las enciende con la animacion)</summary>
    private static void ActivateChildren(Transform root)
    {
        for (int i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            child.gameObject.SetActive(true);
            ActivateChildren(child);
        }
    }

    /// <summary>
    /// Busca el suelo bajo 'point'. Falla si no hay suelo cerca (borde)
    /// o si el suelo esta mucho mas alto o mas bajo (pared o escalon)
    /// </summary>
    private static bool FindGround(Vector2 point, out float groundY)
    {
        groundY = point.y;
        var start = new Vector2(point.x, point.y + MAX_STEP_HEIGHT);
        var hits = Physics2D.RaycastAll(start, Vector2.down, MAX_STEP_HEIGHT * 2);

        float best = float.MaxValue;
        foreach (var hit in hits)
        {
            var collider = hit.collider;
            if (collider == null || collider.isTrigger || IsCharacter(collider.transform))
                continue;

            // Solo cuenta el escenario (suelo y paredes); los objetos interactuables, escaleras, etc. no
            string layer = LayerMask.LayerToName(collider.gameObject.layer);
            bool oneWay = layer.Contains("One Way");
            if (!oneWay && !layer.Contains("Obstacle"))
                continue;

            // El rayo empezo dentro de algo solido: hay una pared
            // (en las plataformas de un solo sentido se puede estar dentro: se ignora)
            if (hit.distance <= 0.001f)
            {
                if (oneWay)
                    continue;
                return false;
            }
            if (hit.distance < best)
            {
                best = hit.distance;
                groundY = hit.point.y;
            }
        }
        return best < float.MaxValue;
    }

    /// <summary>Colisiones del penitente, de los enemigos o de nuestras raices (no son suelo)</summary>
    private static bool IsCharacter(Transform transform)
    {
        var root = transform.root;
        string name = root.name;
        return name == "#Main Player" || name == "Enemies" || name.StartsWith("WH_");
    }

    /// <summary>Para ajustar: que encontro el rayo cuando la primera raiz no sale</summary>
    private static void LogGround(Vector2 point)
    {
        var start = new Vector2(point.x, point.y + MAX_STEP_HEIGHT);
        var hits = Physics2D.RaycastAll(start, Vector2.down, MAX_STEP_HEIGHT * 2);
        var text = new System.Text.StringBuilder($"Raices: no salio la primera raiz en {point}. Rayo:");
        foreach (var hit in hits)
        {
            var c = hit.collider;
            if (c == null)
                continue;
            text.Append($" [{c.transform.root.name}/{c.name} capa={LayerMask.LayerToName(c.gameObject.layer)} trigger={c.isTrigger} dist={hit.distance:0.00}]");
        }
        ModLog.Info(text.ToString());
    }

    // ---------- Barra (pruebas) ----------

    private static void FillBar()
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        if (player == null)
            return;
        if (_filler == null)
        {
            var stuff = player.transform.Find(WEAPON_PATH + "/abilities/berserkModeStuff");
            _filler = stuff != null ? stuff.GetComponent<MeaCulpaBerserkModeFiller>() : null;
            if (_filler == null)
                return;
        }
        // Justo al cargar la sala el llenador aun no esta listo y falla: se reintenta en el siguiente frame
        try
        {
            _filler.ForceFill();
            _needFill = false;
        }
        catch
        {
        }
    }

    // ---------- Penitente quieto ----------

    private static void SetPlayerLocked(bool locked)
    {
        Main.WeaponHearts.InputHandler.InputBlocked = locked;
    }

    private static void HoldPlayer()
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        if (player == null)
            return;
        int id = player.GetInstanceID();
        if (_motor == null || id != _playerId)
        {
            _playerId = id;
            var controller = player.GetComponentInChildren<CharacterController2D>();
            _motor = controller != null ? controller.characterMotor : null;
        }
        _motor?.ResetVelocityX();
    }

    private static void Stop()
    {
        _running = false;
        if (KneelAnimation.Busy)
            KneelAnimation.GetUp();
        SetPlayerLocked(false);

        // Termina el pacto junto con el ataque
        var pact = MeaCulpaPact.Pact;
        if (pact != null && MeaCulpaPact.PactActive)
            pact.berserkModeTimeleft = 0.01f;
    }

    /// <summary>Al cambiar de sala: se corta la hilera</summary>
    public static void OnSceneLoaded()
    {
        foreach (var e in _alive)
        {
            if (e.Obj != null)
                Object.Destroy(e.Obj);
            if (e.Hit != null)
                Object.Destroy(e.Hit);
        }
        _alive.Clear();
        if (_running)
            Stop();
        KneelAnimation.Cancel();
        _wasPact = false;
        _cutLeft = -1;
        _filler = null;
        _needFill = true;
    }
}
