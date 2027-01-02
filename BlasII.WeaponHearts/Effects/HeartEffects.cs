using BlasII.ModdingAPI;
using BlasII.WeaponHearts.Data;
using Il2CppTGK.Game;
using Il2CppTGK.Game.Components.Attack.Data;
using Il2CppTGK.Game.Components.StatsSystem;
using Il2CppTGK.Game.Components.StatsSystem.Data;
using System.Collections.Generic;
using UnityEngine;

namespace BlasII.WeaponHearts.Effects;

/// <summary>
/// Aplica los efectos de los objetos equipados usando el sistema de bonificaciones del juego
/// (el mismo que usan las cuentas de rosario y las figuras)
/// </summary>
internal static class HeartEffects
{
    private const string PREFIX = "WH_";

    // Bonificaciones que pusimos, para poder quitarlas despues
    private static readonly List<string> _attackModifiers = new();
    private static readonly List<string> _resistances = new();
    private static readonly List<(BonuseableStatID stat, string id)> _bonuses = new();

    // Se guarda el componente de estadisticas para no buscarlo cada frame
    private static GameObject _statsOwner;
    private static StatsComponent _stats;

    public static StatsComponent PlayerStats
    {
        get
        {
            var player = CoreCache.PlayerSpawn?.PlayerInstance;
            if (player == null)
                return null;

            if (_stats == null || _statsOwner == null || player.Pointer != _statsOwner.Pointer)
            {
                _statsOwner = player;
                _stats = player.GetComponent<StatsComponent>();
            }
            return _stats;
        }
    }

    /// <summary>Cada cuanto se revisa si el jugador cambio de arma (segundos)</summary>
    private const float WEAPON_CHECK_INTERVAL = 0.1f;
    private static float _weaponCheckLeft;

    // Ultimo equipo pedido (arma → objeto), para aplicarlo cuando el jugador exista (al cargar partida aun no existe)
    private static Dictionary<string, string> _requested = new();
    private static bool _pending;
    private static StatsComponent _appliedTo;
    private static string _appliedWeapon;

    /// <summary>
    /// Guarda lo equipado en cada arma y vuelve a aplicar los efectos.
    /// Solo cuenta el objeto del arma que el jugador lleva en la mano
    /// </summary>
    public static void Refresh(IReadOnlyDictionary<string, string> equipped)
    {
        _requested = new Dictionary<string, string>();
        foreach (var pair in equipped)
            _requested[pair.Key] = pair.Value;
        _pending = true;
        TryApply();
    }

    /// <summary>
    /// Llamar cada frame: aplica los efectos pendientes en cuanto aparece el jugador,
    /// y los vuelve a aplicar si el jugador cambia (nueva partida, muerte, etc.) o cambia de arma
    /// </summary>
    public static void Update()
    {
        var stats = PlayerStats;
        if (stats == null)
            return;

        if (_appliedTo == null || stats.Pointer != _appliedTo.Pointer)
            _pending = true;

        _weaponCheckLeft -= Time.unscaledDeltaTime;
        if (_weaponCheckLeft <= 0)
        {
            _weaponCheckLeft = WEAPON_CHECK_INTERVAL;
            if (CurrentWeapon.Get() != _appliedWeapon)
                _pending = true;
        }

        if (_pending)
            TryApply();
    }

    private static void TryApply()
    {
        var stats = PlayerStats;
        if (stats == null)
            return;

        _pending = false;
        _appliedTo = stats;
        _appliedWeapon = CurrentWeapon.Get();

        RemoveAll(stats);
        PrayerDuration.ExtraTime = 0;
        DashMomentum.Enabled = false;
        MeaCulpaPact.ParryEnabled = false;
        MeaCulpaPact.Duration = 0;
        MeaCulpaPact.DamageTaken = 0;
        MotionInputs.Enabled = false;
        RootsWave.Enabled = false;
        RootsWave.FastFill = false;

        if (_appliedWeapon != null && _requested.TryGetValue(_appliedWeapon, out string id) && !string.IsNullOrEmpty(id))
            ApplyItem(stats, id);
    }

    /// <summary>Aplica los efectos de effect.json del objeto</summary>
    private static void ApplyItem(StatsComponent stats, string id)
    {
        var info = HeartDatabase.Find(id);
        if (info == null)
        {
            ModLog.Error($"No existe la carpeta del objeto equipado {id}");
            return;
        }

        for (int i = 0; i < info.Effects.Count; i++)
        {
            var effect = info.Effects[i];
            string key = $"{id}_{i}";
            int percent = Mathf.RoundToInt(effect.Percent);

            switch (effect.Type?.Trim().ToLowerInvariant())
            {
                // +X% de daño con un arma (vacio = la del objeto, All = todas)
                case "weapondamage":
                    string weapon = string.IsNullOrWhiteSpace(effect.Weapon) ? info.Weapon : effect.Weapon.Trim();
                    if (weapon.Equals("All", System.StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (string w in HeartDatabase.WEAPONS)
                            AddWeaponDamage(stats, $"{key}_{w}", w, percent);
                    }
                    else
                    {
                        AddWeaponDamage(stats, key, weapon, percent);
                    }
                    break;

                // +X% de daño de los rezos
                case "prayerdamage":
                    AddPrayerDamage(stats, key, percent);
                    break;

                // +X% de daño recibido (100 = el doble, -50 = la mitad)
                case "damagetaken":
                    AddDamageTaken(stats, key, percent);
                    break;

                // +X% de coste de fervor de los rezos
                case "fervourcost":
                    AddStat(stats, key, "Prayer Fervour Cost Factor", 0, percent);
                    break;

                // Segundos extra para los rezos por tiempo
                case "prayerduration":
                    PrayerDuration.ExtraTime += effect.Seconds;
                    break;

                // Mantener la velocidad del dash despues de hacerlo
                case "dashmomentum":
                    DashMomentum.Enabled = true;
                    break;

                // Parry permitido durante el Pacto Culposo de Mea Culpa
                case "pactparry":
                    MeaCulpaPact.ParryEnabled = true;
                    break;

                // +X% de daño recibido solo mientras dura el Pacto Culposo
                case "pactdamagetaken":
                    MeaCulpaPact.DamageTaken = percent;
                    break;

                // Mea Culpa: el Pacto Culposo se cambia por una hilera de raices
                case "rootswave":
                    RootsWave.Enabled = true;
                    break;

                // PRUEBAS: la barra del pacto se llena sola
                case "pactfastfill":
                    RootsWave.FastFill = true;
                    break;

                // Finales de combo con movimientos de juego de pelea (Mea Culpa y Ruego al Alba)
                case "motioninputs":
                    MotionInputs.Enabled = true;
                    break;

                // Duracion del Pacto Culposo en segundos
                case "pactduration":
                    MeaCulpaPact.Duration = effect.Seconds;
                    break;

                // Cualquier estadistica del juego por su nombre interno
                case "stat":
                    AddStat(stats, key, effect.Stat, effect.Value, percent);
                    break;

                default:
                    ModLog.Error($"{info.Folder}/effect.json: tipo de efecto desconocido '{effect.Type}'");
                    break;
            }
        }

        ModLog.Info($"Efectos aplicados: {id} ({info.Effects.Count})");
    }

    // ---------- Tipos de efecto ----------

    /// <summary>+X% de daño con un arma</summary>
    private static void AddWeaponDamage(StatsComponent stats, string itemId, string weaponName, int percent)
    {
        var weapon = FindAsset<WeaponID>(weaponName);
        if (weapon == null)
        {
            ModLog.Error($"No se encontro el arma {weaponName}");
            return;
        }

        var modifier = new AttackModifier
        {
            source = BaseModifier.Sources.Weapon,
            weapon = weapon,
            damageType = BaseModifier.DamageTypes.All,
            modifiesDamage = true,
            percentage = percent,
        };
        AddAttackModifier(stats, $"{PREFIX}{itemId}_WPN", modifier);
    }

    /// <summary>+X% de daño de todos los rezos</summary>
    private static void AddPrayerDamage(StatsComponent stats, string itemId, int percent)
    {
        var modifier = new AttackModifier
        {
            source = BaseModifier.Sources.Prayer,
            damageType = BaseModifier.DamageTypes.All,
            modifiesDamage = true,
            percentage = percent,
        };
        AddAttackModifier(stats, $"{PREFIX}{itemId}_PRAYER", modifier);
    }

    /// <summary>+X% de daño recibido (resistencia global negativa)</summary>
    private static void AddDamageTaken(StatsComponent stats, string itemId, int percent)
    {
        string caption = $"{PREFIX}{itemId}_TAKEN";
        var resistance = new Resistence
        {
            attackID = stats.globalResistance,
            percentage = -percent,
            caption = caption,
            id = caption.GetHashCode(),
        };
        stats.AddResistance(caption, resistance);
        _resistances.Add(caption);
    }

    /// <summary>Suma una cantidad fija y/o un porcentaje a una estadistica del juego (por nombre)</summary>
    private static void AddStat(StatsComponent stats, string itemId, string statName, float addition, int percent)
    {
        var stat = string.IsNullOrWhiteSpace(statName) ? null : FindAsset<ModifiableStatID>(statName.Trim());
        if (stat == null)
        {
            ModLog.Error($"No se encontro la estadistica '{statName}'");
            return;
        }

        string bonusId = $"{PREFIX}{itemId}_{statName}";
        stats.AddBonus(stat, bonusId, Mathf.RoundToInt(addition), percent);
        _bonuses.Add((stat, bonusId));
    }

    // ---------- Utilidades ----------

    private static void AddAttackModifier(StatsComponent stats, string caption, AttackModifier modifier)
    {
        modifier.caption = caption;
        modifier.id = caption.GetHashCode();
        stats.AddAttackModifier(caption, modifier);
        _attackModifiers.Add(caption);
    }

    private static void RemoveAll(StatsComponent stats)
    {
        foreach (string caption in _attackModifiers)
            stats.RemoveAttackModifier(caption);
        foreach (string caption in _resistances)
            stats.RemoveResistance(caption);
        foreach (var (stat, id) in _bonuses)
            stats.RemoveBonus(stat, id);

        _attackModifiers.Clear();
        _resistances.Clear();
        _bonuses.Clear();
    }

    private static readonly Dictionary<string, Object> _assetCache = new();

    private static T FindAsset<T>(string name) where T : Object
    {
        string key = typeof(T).Name + ":" + name;
        if (_assetCache.TryGetValue(key, out var cached) && cached != null)
            return cached.TryCast<T>();

        foreach (var asset in Resources.FindObjectsOfTypeAll<T>())
        {
            if (asset.name == name)
            {
                _assetCache[key] = asset;
                return asset;
            }
        }
        return null;
    }
}
