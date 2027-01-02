using HarmonyLib;
using Il2CppLightbug.Kinematic2D.Implementation;
using Il2CppTGK.Game;
using Il2CppTGK.Game.Components.Attack;
using Il2CppTGK.Game.Components.Attack.Data;
using Il2CppTGK.Game.Components.StatsSystem;
using Il2CppTGK.Game.Components.StatsSystem.Data;
using UnityEngine;

namespace BlasII.WeaponHearts.Effects;

/// <summary>
/// Efectos sobre el Pacto Culposo de Mea Culpa (internamente "modo berserk"):
/// - PactParry: permite hacer parry durante el pacto (el juego apaga el parry mientras dura)
/// - PactDuration: cambia la duracion del pacto (el juego trae 10 segundos)
/// - PactDamageTaken: +X% de daño recibido mientras dura el pacto
/// </summary>
internal static class MeaCulpaPact
{
    /// <summary>Permitir el parry durante el pacto</summary>
    public static bool ParryEnabled;

    /// <summary>Duracion del pacto en segundos (0 = la del juego)</summary>
    public static float Duration;

    /// <summary>+X% de daño recibido solo mientras el pacto esta activo (0 = nada)</summary>
    public static int DamageTaken;

    private const float SEARCH_INTERVAL = 1f;

    /// <summary>
    /// Durante el pacto, al terminar el parry el controlador del personaje lo sigue teniendo
    /// en su lista de habilidades en curso (aunque el parry ya esta inactivo). Mientras siga ahi,
    /// el personaje no puede girar, saltar, atacar ni hacer dash. Si pasa este tiempo asi, se saca de la lista
    /// </summary>
    private const float STUCK_TIME = 0.05f;
    private static float _stuckTime;
    private static ICharacterAbility _parryAbility;

    private static GameObject _player;
    private static float _searchLeft;
    private static MeaCulpaBerserkModeActivator _pact;
    private static BladeParryAbility _parry;
    private static float _originalDuration = -1;

    public static MeaCulpaBerserkModeActivator Pact => _pact;
    public static BladeParryAbility Parry => _parry;
    public static MeaCulpaBerserkModeActivator Pact => _pact;

    /// <summary>True mientras el pacto esta activo</summary>
    public static bool PactActive => _pact != null && _pact.currentState.ToString() == "EXECUTING";

    public static void Update()
    {
        if (!FindComponents())
            return;

        // Duracion: se cambia la del juego y se devuelve la original al quitar el corazon
        if (_originalDuration < 0)
            _originalDuration = _pact.berserkModeDuration;
        float wanted = Duration > 0 ? Duration : _originalDuration;
        if (_pact.berserkModeDuration != wanted)
            _pact.berserkModeDuration = wanted;

        KeepParryEnabled();
        UnstickParry();
        UpdateParryWindow();
        UpdateDamagePenalty();
    }

    /// <summary>Durante el pacto el juego apaga el parry: se vuelve a encender</summary>
    public static void KeepParryEnabled()
    {
        if (!ParryEnabled || _parry == null || !PactActive)
            return;
        if (!_parry.isEnabled)
            _parry.EnableAbility(true);
    }

    // Ventana de parry llevada por el mod durante el pacto.
    // En el pacto el parry no llega a ejecutarse (se queda en IDLE): la animacion abre la ventana
    // pero nadie la cierra, y el juego rechaza el bloqueo. Aqui se cuenta la ventana a mano.
    private static float _window;

    private static void UpdateParryWindow()
    {
        if (!ParryEnabled || _parry == null || !PactActive || _parry.currentState.ToString() == "EXECUTING")
        {
            _window = 0;
            return;
        }

        // La animacion del parry vuelve a abrir la ventana: se nota porque el valor sube
        float game = _parry.parryWindowRemainingTime;
        if (game > _window + 0.01f)
            _window = game;
        else
            _window = Mathf.Max(0, _window - Time.deltaTime);

        // Se cierra tambien la del juego para que no se quede abierta para siempre
        _parry.parryWindowRemainingTime = _window;
        if (_window <= 0 && _parry.perfectParryWindowRemainingTime > 0)
            _parry.perfectParryWindowRemainingTime = 0;
    }

    private const string PENALTY_ID = "WH_PACT_TAKEN";
    private static StatsComponent _penaltyOn;

    /// <summary>Pone el daño extra al empezar el pacto y lo quita al terminar</summary>
    private static void UpdateDamagePenalty()
    {
        var stats = HeartEffects.PlayerStats;
        bool wanted = DamageTaken != 0 && PactActive && stats != null;

        // Si el jugador cambio (muerte, nueva partida) el anterior ya no existe
        if (_penaltyOn != null && (stats == null || _penaltyOn.Pointer != stats.Pointer))
            _penaltyOn = null;

        if (wanted && _penaltyOn == null)
        {
            stats.AddResistance(PENALTY_ID, new Resistence
            {
                attackID = stats.globalResistance,
                percentage = -DamageTaken,
                caption = PENALTY_ID,
                id = PENALTY_ID.GetHashCode(),
            });
            _penaltyOn = stats;
        }
        else if (!wanted && _penaltyOn != null)
        {
            _penaltyOn.RemoveResistance(PENALTY_ID);
            _penaltyOn = null;
        }
    }

    /// <summary>True si durante el pacto este parry esta dentro de su ventana</summary>
    public static bool InPactParryWindow(BladeParryAbility parry) =>
        ParryEnabled && PactActive && _parry != null && parry != null
        && parry.Pointer == _parry.Pointer && _window > 0;

    /// <summary>Saca el parry de la lista de habilidades en curso si ya termino pero quedo ahi</summary>
    private static void UnstickParry()
    {
        if (!ParryEnabled || _parry == null)
        {
            _stuckTime = 0;
            return;
        }

        var controller = _parry.characterController2D;
        if (controller == null || controller.executingAbilities == null)
            return;

        _parryAbility ??= _parry.Cast<ICharacterAbility>();
        bool stuck = _parry.currentState.ToString() != "EXECUTING" && controller.executingAbilities.Contains(_parryAbility);
        if (!stuck)
        {
            _stuckTime = 0;
            return;
        }

        _stuckTime += Time.deltaTime;
        if (_stuckTime < STUCK_TIME)
            return;

        controller.executingAbilities.Remove(_parryAbility);
        controller.interrumpibleAbilities?.Remove(_parryAbility);
        _stuckTime = 0;
    }

    /// <summary>Busca el pacto y el parry de Mea Culpa en el personaje (una vez por personaje)</summary>
    private static bool FindComponents()
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        if (player == null)
            return false;

        if (_player != null && player.Pointer == _player.Pointer && _pact != null && _parry != null)
            return true;

        _searchLeft -= Time.unscaledDeltaTime;
        if (_player != null && player.Pointer == _player.Pointer && _searchLeft > 0)
            return _pact != null && _parry != null;
        _searchLeft = SEARCH_INTERVAL;

        if (_player == null || player.Pointer != _player.Pointer)
            _originalDuration = -1;
        _player = player;
        _pact = null;
        _parry = null;
        _parryAbility = null;

        foreach (var component in player.GetComponentsInChildren<Component>(true))
        {
            if (component == null)
                continue;
            var pact = component.TryCast<MeaCulpaBerserkModeActivator>();
            if (pact != null)
            {
                _pact = pact;
                continue;
            }
            var parry = component.TryCast<BladeParryAbility>();
            if (parry != null && parry.transform.parent != null && parry.transform.parent.name.StartsWith("meaculpa"))
                _parry = parry;
        }
        return _pact != null && _parry != null;
    }

    /// <summary>True si 'ability' es el pacto o el parry de Mea Culpa</summary>
    public static bool IsPact(ICharacterAbility ability) =>
        _pact != null && ability != null && ability.Pointer == _pact.Pointer;

    public static bool IsParry(ICharacterAbility ability) =>
        _parry != null && ability != null && ability.Pointer == _parry.Pointer;
}

// Nota: no se parchean CanBeExecutedConcurrentlyWith del pacto ni del parry.
// Esos metodos reciben una interfaz (ICharacterAbility) y parchearlos hace que el juego se cierre.

// Durante el pacto el juego dice que el parry no puede parar nada (porque no esta "ejecutandose").
// Si la ventana del mod esta abierta y el personaje mira hacia el golpe, se acepta el bloqueo.
[HarmonyPatch(typeof(BladeParryAbility), nameof(BladeParryAbility.CanParryAttack))]
class Parry_CanParryAttack_Patch
{
    public static void Postfix(BladeParryAbility __instance, Il2CppTGK.Game.Components.Attack.Data.AttackInfo attackInfo, ref bool __result)
    {
        if (__result || !MeaCulpaPact.InPactParryWindow(__instance))
            return;
        __result = __instance.IsFacingAttack(attackInfo);
    }
}

// Despues de que el pacto se actualiza (probablemente ahi apaga el parry) se vuelve a encender
[HarmonyPatch(typeof(MeaCulpaBerserkModeActivator), nameof(MeaCulpaBerserkModeActivator.OnUpdate))]
class Pact_Update_Patch
{
    public static void Postfix() => MeaCulpaPact.KeepParryEnabled();
}
