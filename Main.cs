using MelonLoader;

namespace BlasII.WeaponHearts;

internal class Main : MelonMod
{
    public static WeaponHearts WeaponHearts { get; private set; }

    public override void OnLateInitializeMelon()
    {
        WeaponHearts = new WeaponHearts();
    }
}
