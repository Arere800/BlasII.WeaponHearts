using BlasII.ModdingAPI.Persistence;
using System.Collections.Generic;

namespace BlasII.WeaponHearts.Data;

/// <summary>
/// Lo que se guarda con cada partida: que objeto tiene equipado cada arma
/// </summary>
public class HeartsSaveData : SlotSaveData
{
    /// <summary>Arma (id interno) → id del objeto equipado</summary>
    public Dictionary<string, string> Equipped { get; set; } = new();
}
