using BlasII.ModdingAPI.Input;
using HarmonyLib;
using Il2CppLightbug.Kinematic2D.Core;
using Il2CppLightbug.Kinematic2D.Implementation;
using Il2CppTGK.Game;
using Il2CppTGK.Game.Components.Attack;
using Il2CppTGK.Game.Components.Attack.LogicInput;
using Il2CppTGK.Game.Components.Attack.Requesters;
using System.Collections.Generic;
using UnityEngine;

namespace BlasII.WeaponHearts.Effects;

/// <summary>
/// MotionInputs: los ataques finales de los combos de espada se sacan con movimientos de juego de pelea.
///   Media luna adelante (↓↘→) + ataque     → final hacia abajo   (ataque 3C)
///   Dragon punch       (→↓↘) + ataque     → final hacia arriba  (ataque 3B)
///   Medio circulo      (←↙↓↘→) + ataque  → final de 4 golpes   (ataque 4)
/// Salen directamente, sin hacer el combo. Dentro del combo, los finales ahora tambien piden el movimiento
/// (arriba/abajo + ataque y el cuarto golpe ya no los sacan).
/// Los movimientos valen hacia los dos lados (izquierda o derecha).
/// Solo Mea Culpa (WPN101) y Ruego al Alba (WPN03).
/// </summary>
internal static class MotionInputs
{
    public static bool Enabled;

    public enum Kind { None, Down, Up, Finisher, FinisherAlt }

    // Tiempo maximo para hacer todo el movimiento, y para pulsar ataque despues de terminarlo
    // Se cuenta desde que se SUELTA la primera direccion (se puede mantener ← o ↓ todo lo que se quiera)
    // hasta pulsar ataque. El medio circulo tiene mas direcciones, asi que tiene mas tiempo
    private const float MOTION_WINDOW = 0.7f;
    private const float HCF_WINDOW = 0.9f;
    private const float PRESS_TIME = 0.2f;
    // Cuanto tiempo se insiste en el ataque elegido (los requesters se evaluan unos frames despues de pulsar)
    private const float PENDING_TIME = 0.15f;
    private const float DEADZONE = 0.5f;
    // Cuanto despues de pulsar ataque se acepta que termine el movimiento (pulsar a la vez)
    private const float LATE_TIME = 0.08f;
    private static float _attackLeft;
    // En el DP que termina en adelante (→↓↘→), el primer adelante tiene que ser un toque corto,
    // para no confundir "caminar hacia adelante y hacer media luna" con un DP
    private const float DP_TAP_TIME = 0.25f;
    // El medio circulo termina corriendo hacia adelante: al sacar el final se frena al personaje
    // un instante para que no se deslice (en el combo normal el personaje esta quieto)
    private const float STOP_TIME = 0.12f;
    private static float _stopLeft;

    // Direcciones en notacion numerica (5 = neutro), mirando a la derecha
    private struct Step { public int Dir; public float Time; }
    private static readonly List<Step> _history = new();
    private static int _lastDir = 5;

    private static Kind _pending;
    private static float _pendingLeft;
    private static bool _forced;

    // Movimientos: los pasos entre parentesis (negativos) son opcionales
    private static readonly int[] HCF = { 4, -1, 2, -3, 6 };
    private static readonly int[] QCF = { 2, -3, 6 };

    private static CharacterMotor2D _motor;
    private static int _playerId;

    public static void Update()
    {
        if (!Enabled)
        {
            _pending = Kind.None;
            _history.Clear();
            return;
        }

        float now = Time.time;
        var input = Main.WeaponHearts.InputHandler;
        int dir = ToDirection(input.GetAxis(AxisType.MoveHorizontal), input.GetAxis(AxisType.MoveVertical));
        if (dir != _lastDir)
        {
            _lastDir = dir;
            if (dir != 5)
                _history.Add(new Step { Dir = dir, Time = now });
        }
        // Se borra una direccion cuando ya hace mucho que se solto (la siguiente empezo hace mucho)
        while (_history.Count > 1 && now - _history[1].Time > HCF_WINDOW)
            _history.RemoveAt(0);

        // El juego ya acepto el final en el frame anterior: no se insiste mas (no se repite el ataque)
        if (_forced)
        {
            if (_pending == Kind.Finisher)
                _stopLeft = STOP_TIME;
            _forced = false;
            _pending = Kind.None;
        }

        if (_stopLeft > 0)
        {
            _stopLeft -= Time.deltaTime;
            if (IsGrounded())
                _motor.ResetVelocityX();
        }

        if (_pending != Kind.None)
        {
            _pendingLeft -= Time.deltaTime;
            if (_pendingLeft <= 0)
                _pending = Kind.None;
        }

        if (input.GetButtonDown(ButtonType.Attack) && IsGrounded())
            _attackLeft = LATE_TIME;

        // Ataque pulsado a la vez que la ultima direccion: a veces el boton llega un frame antes
        // que la direccion, asi que se sigue buscando el movimiento un instante despues de pulsar
        if (_attackLeft > 0)
        {
            var kind = Detect(now);
            if (kind != Kind.None)
            {
                _pending = kind;
                _pendingLeft = PENDING_TIME;
                _forced = false;
                _attackLeft = 0;
                _history.Clear();
            }
            else
            {
                _attackLeft -= Time.deltaTime;
            }
        }
    }

    private static int ToDirection(float x, float y)
    {
        int h = x > DEADZONE ? 1 : x < -DEADZONE ? -1 : 0;
        int v = y > DEADZONE ? 1 : y < -DEADZONE ? -1 : 0;
        return 5 + h + v * 3;
    }

    /// <summary>Busca el movimiento al final del historial (tambien en espejo)</summary>
    private static Kind Detect(float now)
    {
        if (_history.Count == 0 || now - _history[_history.Count - 1].Time > PRESS_TIME)
            return Kind.None;

        // El mas largo primero: el medio circulo contiene la media luna
        if (Matches(HCF, now, HCF_WINDOW)) return Kind.Finisher;
        if (MatchesDP(now)) return Kind.Up;
        if (Matches(QCF, now, MOTION_WINDOW)) return Kind.Down;
        return Kind.None;
    }

    /// <summary>
    /// DP permisivo: adelante (o abajo-adelante), despues abajo, y terminar en abajo-adelante,
    /// aceptando direcciones de mas en medio (por ejemplo →↘↓↘, al rodar el stick o al soltar teclas)
    /// </summary>
    private static bool MatchesDP(float now) => MatchesDPSide(now, false) || MatchesDPSide(now, true);

    private static bool MatchesDPSide(float now, bool mirror)
    {
        int forward = Mirror(6, mirror), down = 2, downForward = Mirror(3, mirror);
        int last = _history.Count - 1;

        // Se acepta terminar en adelante despues de abajo-adelante (→↓↘→)
        bool endsForward = false;
        if (_history[last].Dir == forward && last > 0 && _history[last - 1].Dir == downForward)
        {
            endsForward = true;
            last--;
        }
        if (_history[last].Dir != downForward)
            return false;

        // Hacia atras: primero un abajo, y antes de el un adelante o abajo-adelante
        bool sawDown = false;
        for (int i = last - 1; i >= 0; i--)
        {
            // Cuenta desde que se solto esta direccion (cuando empezo la siguiente)
            if (now - _history[i + 1].Time > MOTION_WINDOW)
                break;
            int d = _history[i].Dir;
            if (!sawDown)
            {
                if (d == down)
                    sawDown = true;
                else if (d != downForward)
                    return false;
            }
            else if (d == forward || d == downForward)
            {
                if (!endsForward)
                    return true;
                // Toque corto de adelante (si se mantuvo, era caminar + media luna)
                float held = _history[i + 1].Time - _history[i].Time;
                return held <= DP_TAP_TIME;
            }
            else if (d != down)
            {
                return false;
            }
        }
        return false;
    }

    private static bool Matches(int[] motion, float now, float window) =>
        MatchesSide(motion, now, window, false) || MatchesSide(motion, now, window, true);

    private static bool MatchesSide(int[] motion, float now, float window, bool mirror)
    {
        int i = _history.Count - 1;
        int first = -1;
        for (int m = motion.Length - 1; m >= 0; m--)
        {
            bool optional = motion[m] < 0;
            int wanted = Mirror(System.Math.Abs(motion[m]), mirror);
            if (i >= 0 && _history[i].Dir == wanted)
            {
                first = i;
                i--;
            }
            else if (!optional)
            {
                return false;
            }
        }
        // El tiempo empieza al soltar la primera direccion del movimiento
        if (first < 0 || first + 1 >= _history.Count)
            return false;
        return now - _history[first + 1].Time <= window;
    }

    private static int Mirror(int dir, bool mirror)
    {
        if (!mirror) return dir;
        int col = (dir - 1) % 3;
        return dir - col + (2 - col);
    }

    private static bool IsGrounded()
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        if (player == null)
            return false;
        int id = player.GetInstanceID();
        if (_motor == null || id != _playerId)
        {
            _playerId = id;
            var controller = player.GetComponentInChildren<CharacterController2D>();
            _motor = controller != null ? controller.characterMotor : null;
        }
        return _motor != null && _motor.IsGrounded;
    }

    // ---------- Requesters ----------

    private static readonly Dictionary<System.IntPtr, Kind> _kinds = new();

    /// <summary>Que final es el ataque de este requester (por el nombre del ataque, ej. WPN101_M01_03B)</summary>
    private static Kind GetKind(AttackRequester requester)
    {
        if (_kinds.TryGetValue(requester.Pointer, out var kind))
            return kind;

        kind = Kind.None;
        var attack = requester.GetRequestedAttack();
        string name = attack != null ? attack.name : string.Empty;
        if (name.StartsWith("WPN101_M01_") || name.StartsWith("WPN03_M01_"))
        {
            string end = name.Substring(name.LastIndexOf('_') + 1);
            kind = end switch
            {
                "03B" or "3B" => Kind.Up,
                "03C" or "3C" => Kind.Down,
                "04" or "4" => Kind.Finisher,
                "04B" or "4B" => Kind.FinisherAlt,
                _ => Kind.None,
            };
        }
        _kinds[requester.Pointer] = kind;
        return kind;
    }

    /// <summary>Despues de que el juego decide si el requester pide su ataque</summary>
    public static void AfterEvaluate(AttackRequester requester, ref bool result)
    {
        if (!Enabled)
            return;

        var kind = GetKind(requester);

        if (_pending != Kind.None)
        {
            // El final pedido gana; los demas ataques de suelo se callan
            if (kind == _pending)
            {
                result = true;
                _forced = true;
            }
            else if (kind == Kind.FinisherAlt && _pending == Kind.Finisher)
                return; // la variante del cuarto golpe sigue sus propias reglas
            else
                result = false;
            return;
        }

        // Sin movimiento los finales no salen
        if (kind != Kind.None)
            result = false;
    }

    public static void ClearCache() => _kinds.Clear();
}

[HarmonyPatch(typeof(SimpleAttackRequester), nameof(SimpleAttackRequester.Evaluate))]
class Simple_Evaluate_Patch
{
    public static void Postfix(SimpleAttackRequester __instance, ref bool __result) =>
        MotionInputs.AfterEvaluate(__instance, ref __result);
}

[HarmonyPatch(typeof(GroundUpperAttackRequester), nameof(GroundUpperAttackRequester.Evaluate))]
class GroundUpper_Evaluate_Patch
{
    public static void Postfix(GroundUpperAttackRequester __instance, ref bool __result) =>
        MotionInputs.AfterEvaluate(__instance, ref __result);
}

// El DP termina con abajo pulsado: sin esto el juego hace el ataque agachado en vez del final.
// El tipo se busca por nombre porque no se sabe en que espacio de nombres esta.
[HarmonyPatch]
class Crouch_Evaluate_Patch
{
    static System.Type Type => AccessTools.TypeByName("CrouchAttackRequester");

    static bool Prepare()
    {
        if (Type == null)
            BlasII.ModdingAPI.ModLog.Error("No se encontro CrouchAttackRequester (el DP puede salir como ataque agachado)");
        return Type != null;
    }

    static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(Type, "Evaluate");

    public static void Postfix(AttackRequester __instance, ref bool __result) =>
        MotionInputs.AfterEvaluate(__instance, ref __result);
}
