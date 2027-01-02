using BlasII.ModdingAPI;
using Il2CppTGK.Game;
using System.Collections.Generic;
using UnityEngine;

namespace BlasII.WeaponHearts.Effects;

/// <summary>
/// El penitente se arrodilla (animacion propia del penitente, asi respeta la skin):
/// baja, se queda arrodillado hasta que se le diga, y se levanta.
/// Se reproduce en todos los animadores del penitente (armadura, arma, efectos) a la vez.
/// </summary>
internal static class KneelAnimation
{
    // Posibles nombres de los estados (no se sabe el nombre exacto; se prueban todos y se usa el primero que exista)
    private static readonly string[] DOWN = { "Player_KneelingKneelDown_wieldingLightWeapon_armor00", "KneelingKneelDown", "KneelDown", "Kneel Down", "Kneel_Down", "Kneeling Down", "Kneel" };
    private static readonly string[] LOOP = { "Player_KneelingKneelLoop_wieldingLightWeapon_armor00", "KneelingKneelLoop", "KneelLoop", "Kneel Loop", "Kneel_Loop", "Kneeling Loop", "Kneeling" };
    private static readonly string[] UP = { "Player_KneelingGetUp_wieldingLightWeapon_armor00", "KneelingGetUp", "GetUp", "Get Up", "Get_Up", "Kneel Get Up", "KneelGetUp" };

    public const float DOWN_TIME = 0.62f;
    public const float UP_TIME = 0.36f;

    private static readonly List<Animator> _animators = new();
    private static int _down, _loop, _up;
    private static bool _searched, _found, _logged;
    private static int _state; // 0 nada, 1 bajando, 2 arrodillado, 3 levantandose
    private static float _time;

    public static bool Found => _found;

    private static bool Prepare()
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        if (player == null)
            return false;

        _animators.Clear();
        Animator main = null;
        foreach (var animator in player.GetComponentsInChildren<Animator>(true))
        {
            var controller = animator.runtimeAnimatorController;
            if (controller == null)
                continue;
            string name = controller.name;
            if (!name.StartsWith("Player Controller") && !name.StartsWith("Base Player Controller"))
                continue;
            _animators.Add(animator);
            if (animator.name == "armor_indexed")
                main = animator;
        }
        if (main == null && _animators.Count > 0)
            main = _animators[0];
        if (main == null)
            return false;

        if (!_searched)
        {
            _searched = true;
            _down = FindState(main, DOWN);
            _loop = FindState(main, LOOP);
            _up = FindState(main, UP);
            _found = _down != 0 && _loop != 0 && _up != 0;
        }
        if (!_found && !_logged)
        {
            _logged = true;
            LogAnimator(main);
        }
        return _found;
    }

    private static int FindState(Animator animator, string[] names)
    {
        foreach (string name in names)
        {
            foreach (string candidate in new[] { name, name + "_IC", "Base Layer." + name, "Base Layer." + name + "_IC" })
            {
                int hash = Animator.StringToHash(candidate);
                if (animator.HasState(0, hash))
                {
                    ModLog.Info($"Arrodillarse: estado '{candidate}'");
                    return hash;
                }
            }
        }
        return 0;
    }

    /// <summary>Para ajustar: parametros del animador (por si arrodillarse se activa con uno)</summary>
    private static void LogAnimator(Animator animator)
    {
        var text = new System.Text.StringBuilder("Arrodillarse: no se encontraron los estados. Parametros de " + animator.name + ":");
        foreach (var p in animator.parameters)
            text.Append($" {p.name}({p.type})");
        text.Append($" | estado actual={animator.GetCurrentAnimatorStateInfo(0).shortNameHash}");
        ModLog.Info(text.ToString());
    }

    private static void Play(int hash)
    {
        foreach (var animator in _animators)
        {
            if (animator != null && animator.isActiveAndEnabled)
                animator.Play(hash, 0, 0f);
        }
    }

    /// <summary>Empieza a arrodillarse. Devuelve false si no se encontro la animacion</summary>
    public static bool Start()
    {
        if (!Prepare())
            return false;
        _state = 1;
        _time = 0;
        Play(_down);
        return true;
    }

    /// <summary>Se levanta (al terminar la ultima erupcion)</summary>
    public static void GetUp()
    {
        if (_state == 0)
            return;
        _state = 3;
        _time = 0;
        Play(_up);
    }

    /// <summary>Cada frame mientras dura: mantiene la pose (el juego intenta ponerle la de estar de pie)</summary>
    public static void Update()
    {
        if (_state == 0 || _animators.Count == 0)
            return;
        _time += Time.deltaTime;

        switch (_state)
        {
            case 1:
                if (_time >= DOWN_TIME)
                {
                    _state = 2;
                    Play(_loop);
                }
                else
                {
                    Keep(_down);
                }
                break;
            case 2:
                Keep(_loop);
                break;
            case 3:
                if (_time >= UP_TIME)
                    _state = 0;
                else
                    Keep(_up);
                break;
        }
    }

    /// <summary>Si el juego cambio de animacion, se vuelve a poner la nuestra (sin reiniciarla)</summary>
    private static void Keep(int hash)
    {
        foreach (var animator in _animators)
        {
            if (animator == null || !animator.isActiveAndEnabled)
                continue;
            if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash != hash && !animator.IsInTransition(0))
                animator.Play(hash, 0, hash == _loop ? 0f : Mathf.Clamp01(_time / (hash == _down ? DOWN_TIME : UP_TIME)));
        }
    }

    public static bool Busy => _state != 0;

    public static void Cancel()
    {
        _state = 0;
        _animators.Clear();
    }
}
