using BlasII.ModdingAPI;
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

    private static StatsComponent PlayerStats
    {
        get
        {
            var player = CoreCache.PlayerSpawn?.PlayerInstance;
            return player != null ? player.GetComponent<StatsComponent>() : null;
        }
    }

    // Ultima lista pedida, para aplicarla cuando el jugador exista (al cargar partida aun no existe)
    private static List<string> _requested = new();
    private static bool _pending;
    private static StatsComponent _appliedTo;

    /// <summary>Quita todo y vuelve a aplicar los efectos de los objetos equipados</summary>
    public static void Refresh(IEnumerable<string> equippedIds)
    {
        _requested = new List<string>(equippedIds);
        _pending = true;
        TryApply();
    }

    /// <summary>
    /// Llamar cada frame: aplica los efectos pendientes en cuanto aparece el jugador,
    /// y los vuelve a aplicar si el jugador cambia (nueva partida, muerte, etc.)
    /// </summary>
    public static void Update()
    {
        var stats = PlayerStats;
        if (stats == null)
            return;

        if (_appliedTo == null || stats.Pointer != _appliedTo.Pointer)
            _pending = true;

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
        IEnumerable<string> equippedIds = _requested;

        RemoveAll(stats);
        PrayerDuration.ExtraTime = 0;
        DashMomentum.Enabled = false;

        foreach (string id in equippedIds)
            ApplyItem(stats, id);
    }

    private static void ApplyItem(StatsComponent stats, string id)
    {
        switch (id)
        {
            // Corazon de los Oleos: +30% daño de la Mea Culpa, recibes el doble de daño
            case "COR01":
                AddWeaponDamage(stats, id, "Mea Culpa", 30);
                AddDamageTaken(stats, id, 100);
                break;

            // Humeante Corazon de Incienso: +100% daño de rezos, +5 s a los rezos por tiempo,
            // rezos cuestan el doble (falta: Peteneras y Carcelera)
            case "COR02":
                AddPrayerDamage(stats, id, 100);
                AddStatPercent(stats, id, "Prayer Fervour Cost Factor", 100);
                PrayerDuration.ExtraTime += 5;
                break;

            // Brillante Corazon del Alba: despues del dash se camina a la velocidad del dash
            // hasta quedarse quieto, recibes el doble de daño
            case "COR03":
                DashMomentum.Enabled = true;
                AddDamageTaken(stats, id, 100);
                break;
        }

        ModLog.Info($"Efectos aplicados: {id}");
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

    /// <summary>+X% a una estadistica del juego (por nombre)</summary>
    private static void AddStatPercent(StatsComponent stats, string itemId, string statName, int percent)
    {
        var stat = FindAsset<ModifiableStatID>(statName);
        if (stat == null)
        {
            ModLog.Error($"No se encontro la estadistica {statName}");
            return;
        }

        string bonusId = $"{PREFIX}{itemId}_{statName}";
        stats.AddBonus(stat, bonusId, 0, percent);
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
