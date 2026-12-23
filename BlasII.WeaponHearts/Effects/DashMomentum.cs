using BlasII.ModdingAPI;
using Il2CppGame._3rd_party.Kinematic2D.Implementation.Scripts.Character_Abilities;
using Il2CppGame._3rd_party.Kinematic2D.Implementation.Scripts.Character_Abilities.Movement;
using Il2CppLightbug.Kinematic2D.Implementation;
using Il2CppTGK.Game;
using Il2CppTGK.Game.Components.Abilities;
using UnityEngine;

namespace BlasII.WeaponHearts.Effects;

/// <summary>
/// Brillante Corazon del Alba: despues de un dash se sigue caminando a la velocidad del dash,
/// hasta que el personaje se queda quieto
/// </summary>
internal static class DashMomentum
{
    /// <summary>Activado por el objeto equipado</summary>
    public static bool Enabled { get; set; }

    private const float STOP_SPEED = 0.5f;

    /// <summary>Al terminar el dash el juego pone la velocidad en 0 un instante y vuelve a acelerar</summary>
    private const float GRACE_TIME = 0.3f;

    /// <summary>Tiempo quieto necesario para perder el impulso</summary>
    private const float STILL_TIME = 0.1f;

    private static float _boostTime;
    private static float _stillTime;

    private static GameObject _player;
    private static Dash _dash;
    private static AirDash _airDash;
    private static HorizontalMovement _movement;

    // Dash aereo: no tiene contador de tiempo, se detecta cuando baja la cantidad de dashes disponibles
    private static int _lastAirDashes;
    private static float _airDashTimeLeft;
    private static bool _wasAirDashing;

    private static bool _wasDashing;
    private static bool _boosted;
    private static HorizontalMovementProfile _boostedProfile;
    private static float _originalWalkSpeed;

    public static void Update()
    {
        // Sin el corazon equipado no hay nada que hacer (solo terminar un impulso que quedara activo)
        if (!Enabled && !_boosted)
        {
            _wasDashing = false;
            _wasAirDashing = false;
            return;
        }

        if (!FindPlayer())
            return;

        bool groundDashing = _dash.timeLeft > 0;
        bool airDashing = UpdateAirDash();
        bool dashing = groundDashing || airDashing;

        if (!Enabled)
        {
            EndBoost();
            _wasDashing = groundDashing;
            _wasAirDashing = airDashing;
            return;
        }

        // Termino un dash (en el suelo o en el aire): caminar a la velocidad del dash
        if (_wasDashing && !groundDashing)
            StartBoost(_dash.dashSpeed);
        // El dash aereo da la misma velocidad extra que el de suelo
        if (_wasAirDashing && !airDashing && _airDash != null)
            StartBoost(_dash.dashSpeed);
        _wasDashing = groundDashing;
        _wasAirDashing = airDashing;

        if (!_boosted)
            return;

        UpdateGhostTrail();

        // El juego puede cambiar el perfil de movimiento (zonas especiales); si pasa, se termina el impulso
        if (_movement.horizontalData != _boostedProfile)
        {
            EndBoost();
            return;
        }

        // Se pierde al quedarse quieto (sin contar el instante en que termina el dash)
        _boostTime += Time.deltaTime;
        var motor = _dash.characterMotor;
        if (dashing || motor == null || _boostTime < GRACE_TIME || Mathf.Abs(motor.Velocity.x) >= STOP_SPEED)
        {
            _stillTime = 0;
            return;
        }

        _stillTime += Time.deltaTime;
        if (_stillTime >= STILL_TIME)
            EndBoost();
    }

    /// <summary>Devuelve true mientras dura un dash aereo</summary>
    private static bool UpdateAirDash()
    {
        if (_airDash == null)
            return false;

        int dashes = _airDash.airDashesLeft;
        if (dashes < _lastAirDashes)
            _airDashTimeLeft = Mathf.Max(_airDash.dashDuration, 0.1f);
        _lastAirDashes = dashes;

        if (_airDashTimeLeft <= 0)
            return false;

        _airDashTimeLeft -= Time.deltaTime;
        return _airDashTimeLeft > 0;
    }

    private static void StartBoost(float dashSpeed)
    {
        var profile = _movement.horizontalData;
        if (profile == null)
            return;

        if (!_boosted)
        {
            _boostedProfile = profile;
            _originalWalkSpeed = profile.walkSpeed;
            _boosted = true;
        }

        _boostTime = 0;
        _stillTime = 0;

        if (dashSpeed > profile.walkSpeed)
            profile.walkSpeed = dashSpeed;
    }

    private static void EndBoost()
    {
        if (!_boosted)
            return;

        if (_boostedProfile != null)
            _boostedProfile.walkSpeed = _originalWalkSpeed;

        StopGhostTrail();

        _boosted = false;
        _boostedProfile = null;
    }

    // ---------- Estela (afterimage) del dash ----------

    private static bool _trailPlaying;
    private static bool _trailFailed;

    /// <summary>Mantiene la estela del dash mientras dure la velocidad extra</summary>
    private static void UpdateGhostTrail()
    {
        var trail = _dash.ghostTrail;
        if (trail == null || _trailFailed || _dash.timeLeft > 0)
            return;

        try
        {
            if (!trail.ghostTrailEnable)
                trail.Play();

            trail.UpdateTrail(Time.deltaTime);
            _trailPlaying = true;
        }
        catch (System.Exception e)
        {
            ModLog.Error($"Error con la estela del dash: {e.Message}");
            _trailFailed = true;
        }
    }

    private static void StopGhostTrail()
    {
        if (!_trailPlaying)
            return;

        _trailPlaying = false;
        var trail = _dash != null ? _dash.ghostTrail : null;
        if (trail != null && _dash.timeLeft <= 0)
            trail.Stop();
    }

    /// <summary>Busca el dash y el movimiento horizontal del jugador (una vez por personaje)</summary>
    private static bool FindPlayer()
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        if (player == null)
            return false;

        if (_player != null && player.Pointer == _player.Pointer)
            return _dash != null && _movement != null; // ya se busco en este personaje (aunque haya fallado)

        EndBoost();
        _player = player;
        _dash = null;
        _airDash = null;
        _movement = null;

        foreach (var component in player.GetComponentsInChildren<Component>(true))
        {
            if (component == null)
                continue;

            string type = component.GetIl2CppType().Name;
            if (type == "Dash" && _dash == null)
                _dash = component.TryCast<Dash>();
            else if (type == "AirDash" && _airDash == null)
                _airDash = component.TryCast<AirDash>();
            else if (type == "HorizontalMovement" && _movement == null)
                _movement = component.TryCast<HorizontalMovement>();
        }

        if (_dash == null || _movement == null)
            ModLog.Error("No se encontro el dash o el movimiento del jugador");

        return _dash != null && _movement != null;
    }
}
