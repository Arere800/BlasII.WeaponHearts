using BlasII.ModdingAPI;
using Il2CppLightbug.Kinematic2D.Core;
using Il2CppLightbug.Kinematic2D.Implementation;
using Il2CppTGK.Game;
using System.Collections.Generic;
using UnityEngine;

namespace BlasII.WeaponHearts.Effects;

/// <summary>
/// RootsWave (Mea Culpa): en vez de entrar al Pacto Culposo, el penitente clava raices en el suelo
/// y sale una hilera de erupciones de raices hacia donde mira, hasta una pared o un borde.
/// Las raices son las de las ejecuciones (se copian del objeto de ejecucion de un enemigo),
/// con sus propias cajas de golpe. El penitente se queda quieto hasta que termina la hilera.
/// </summary>
internal static class RootsWave
{
    public static bool Enabled;

    private const string ROOTS_CONTROLLER = "ENXX - Generic Execution Animator Controller";
    private const string ROOTS_STATE = "Execution";

    private const float FIRST_DISTANCE = 2.5f;  // primera erupcion, delante del penitente
    private const float STEP = 2.5f;            // distancia entre erupciones
    private const float INTERVAL = 0.2f;        // tiempo entre erupciones
    private const int MAX_ERUPTIONS = 16;
    private const float ROOTS_LIFE = 2.1f;      // lo que dura la animacion de las raices
    private const float END_DELAY = 0.3f;       // quieto un poco despues de la ultima
    private const float MAX_STEP_HEIGHT = 1.0f; // mas desnivel que esto = pared o escalon

    private static GameObject _template;
    private static bool _wasPact;

    // Hilera en curso
    private static bool _running;
    private static float _timer;
    private static int _count;
    private static float _facing;
    private static Vector2 _next;
    private static bool _finished;
    private static float _endTimer;
    private static readonly List<(GameObject obj, float time)> _alive = new();

    private static CharacterMotor2D _motor;
    private static int _playerId;

    public static void Update()
    {
        UpdateAlive();

        var pact = MeaCulpaPact.Pact;
        bool pactActive = MeaCulpaPact.PactActive;

        // El pacto acaba de empezar: se cambia por la hilera de raices
        if (Enabled && pactActive && !_wasPact && !_running)
        {
            if (TryStart())
                pact.berserkModeTimeleft = 0.01f; // el pacto termina enseguida (la barra ya se gasto)
        }
        _wasPact = pactActive;

        if (_running)
            Tick();
    }

    // ---------- Inicio ----------

    private static bool TryStart()
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        if (player == null)
            return false;

        if (!EnsureTemplate())
        {
            ModLog.Info("Raices: no hay ningun enemigo ejecutable en la sala del que copiar las raices; se usa el pacto normal");
            return false;
        }

        var tpo = player.transform.Find("TPO");
        _facing = tpo != null && tpo.lossyScale.x < 0 ? -1 : 1;
        var pos = player.transform.position;
        _next = new Vector2(pos.x + FIRST_DISTANCE * _facing, pos.y);
        _count = 0;
        _timer = 0;
        _finished = false;
        _endTimer = 0;
        _running = true;
        SetPlayerLocked(true);
        return true;
    }

    /// <summary>Guarda una copia de las raices de un enemigo (para poder usarla despues en otras salas)</summary>
    private static bool EnsureTemplate()
    {
        if (_template != null)
            return true;

        foreach (var animator in Resources.FindObjectsOfTypeAll<Animator>())
        {
            var controller = animator.runtimeAnimatorController;
            if (controller == null || controller.name != ROOTS_CONTROLLER)
                continue;
            // Solo objetos de la escena (no los prefabs sueltos)
            if (string.IsNullOrEmpty(animator.gameObject.scene.name))
                continue;

            _template = Object.Instantiate(animator.gameObject);
            _template.name = "WH_RootsTemplate";
            _template.SetActive(false);
            Object.DontDestroyOnLoad(_template);
            ModLog.Info("Raices: copiadas de " + animator.transform.root.name);
            return true;
        }
        return false;
    }

    // ---------- Hilera ----------

    private static void Tick()
    {
        HoldPlayer();

        if (_finished)
        {
            _endTimer += Time.deltaTime;
            if (_endTimer >= END_DELAY)
                Stop();
            return;
        }

        _timer -= Time.deltaTime;
        if (_timer > 0)
            return;
        _timer = INTERVAL;

        if (_count >= MAX_ERUPTIONS || !FindGround(_next, out float groundY))
        {
            _finished = true;
            return;
        }

        Spawn(new Vector2(_next.x, groundY));
        _count++;
        _next = new Vector2(_next.x + STEP * _facing, groundY);
    }

    private static void Spawn(Vector2 position)
    {
        if (_template == null)
        {
            _finished = true;
            return;
        }

        var roots = Object.Instantiate(_template);
        roots.name = "WH_Roots";
        roots.transform.position = new Vector3(position.x, position.y, 0);
        var scale = roots.transform.localScale;
        roots.transform.localScale = new Vector3(Mathf.Abs(scale.x) * _facing, scale.y, scale.z);
        roots.SetActive(true);
        roots.GetComponent<Animator>()?.Play(ROOTS_STATE, 0, 0f);
        _alive.Add((roots, Time.time));
    }

    private static void UpdateAlive()
    {
        for (int i = _alive.Count - 1; i >= 0; i--)
        {
            var (obj, time) = _alive[i];
            if (obj == null || Time.time - time >= ROOTS_LIFE)
            {
                if (obj != null)
                    Object.Destroy(obj);
                _alive.RemoveAt(i);
            }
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
            // El rayo empezo dentro de algo solido: hay una pared
            if (hit.distance <= 0.001f)
                return false;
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
        return name == "#Main Player" || name == "Enemies" || name.StartsWith("EN") || name.StartsWith("WH_");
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
        SetPlayerLocked(false);
    }

    /// <summary>Al cambiar de sala: se corta la hilera (la copia guardada se mantiene)</summary>
    public static void OnSceneLoaded()
    {
        foreach (var (obj, _) in _alive)
        {
            if (obj != null)
                Object.Destroy(obj);
        }
        _alive.Clear();
        if (_running)
            Stop();
        _wasPact = false;
    }
}
