using BlasII.ModdingAPI;
using Il2CppGame._3rd_party.Kinematic2D.Implementation.Scripts.Character_Abilities;
using Il2CppGame._3rd_party.Kinematic2D.Implementation.Scripts.Character_Abilities.Movement;
using Il2CppLightbug.Kinematic2D.Implementation;
using Il2CppTGK.Game;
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
    private static HorizontalMovement _movement;

    private static bool _wasDashing;
    private static bool _boosted;
    private static HorizontalMovementProfile _boostedProfile;
    private static float _originalWalkSpeed;

    public static void Update()
    {
        if (!FindPlayer())
            return;

        bool dashing = _dash.timeLeft > 0;

        if (!Enabled)
        {
            EndBoost();
            _wasDashing = dashing;
            return;
        }

        // Termino un dash: caminar a la velocidad del dash
        if (_wasDashing && !dashing)
            StartBoost();
        _wasDashing = dashing;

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

    private static void StartBoost()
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

        float dashSpeed = _dash.dashSpeed;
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

        if (player == _player && _dash != null && _movement != null)
            return true;

        EndBoost();
        _player = player;
        _dash = null;
        _movement = null;

        foreach (var component in player.GetComponentsInChildren<Component>(true))
        {
            if (component == null)
                continue;

            string type = component.GetIl2CppType().Name;
            if (type == "Dash" && _dash == null)
                _dash = component.TryCast<Dash>();
            else if (type == "HorizontalMovement" && _movement == null)
                _movement = component.TryCast<HorizontalMovement>();
        }

        if (_dash == null || _movement == null)
            ModLog.Error("No se encontro el dash o el movimiento del jugador");

        return _dash != null && _movement != null;
    }
}
