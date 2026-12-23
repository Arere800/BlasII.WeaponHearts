namespace BlasII.WeaponHearts;

/// <summary>
/// Opciones del mod (Modding\config\Weapon Hearts.cfg)
/// </summary>
public class HeartsConfig
{
    /// <summary>Escala del corazon (cada pixel de la imagen se dibuja como un bloque de NxN)</summary>
    public float HeartScale { get; set; } = 3;

    /// <summary>Escala del marco de fondo. Con numeros enteros (1, 2, 3) se ve nitido</summary>
    public float FrameScale { get; set; } = 3;

    /// <summary>Distancia en pantalla desde el borde de abajo del recuadro (positivo = mas arriba)</summary>
    public float BottomMargin { get; set; } = 0;

    /// <summary>Permite equipar desde el inventario en cualquier lugar (normalmente solo en un reclinatorio)</summary>
    public bool EquipAnywhere { get; set; } = false;
}
