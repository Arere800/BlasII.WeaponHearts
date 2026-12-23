# Weapon Hearts (Blasphemous 2)

Brings **Blasphemous 1 style hearts** to Blasphemous 2. Each weapon can have one heart equipped, and every heart gives a bonus with a drawback. Hearts are equipped at a **prie dieu**, where a new figure now watches over you.

> **Work in progress:** for now only the **3 Mea Culpa hearts** are included. You can also [create your own hearts](../../wiki/Creating-Hearts).

<!-- IMAGEN: captura de la ventana de corazones (images/hearts-window.png) -->

## Features

- A hearts window for each weapon, built in the style of the game's menus.
- Hearts are **equipped at a prie dieu** and can be **checked anywhere** from the inventory.
- Only the heart of the **weapon in your hands** is active.
- Equipped hearts are **saved per save slot**.
- A new figure behind every prie dieu, with its own appear animation.
- English and Spanish texts.
- Fully customizable: hearts, effects, images and the prie dieu figure are plain files — see the [Wiki](../../wiki).

## Requirements

- **Blasphemous 2** (version 3.0.0)
- **MelonLoader** and **[Modding API](https://github.com/BrandenEK/BlasII.ModdingAPI) 2.1.0**
- Works in a normal game and in NG+.

## Installation

**With the Blasphemous Mod Installer (recommended, once the mod is listed there):** search for **Weapon Hearts** and click install.

**Manually:**
1. Install MelonLoader and the Modding API.
2. Download `WeaponHearts.zip` from the [latest release](../../releases/latest).
3. Extract it into the game's `Modding` folder. It contains three folders that merge with the existing ones:
   ```
   Modding/
   ├── plugins/WeaponHearts.dll
   ├── data/Weapon Hearts/        (hearts and prie dieu figure)
   └── localization/Weapon Hearts.txt
   ```

## How to use

**Equip hearts at a prie dieu**
1. Kneel at a prie dieu.
2. With the prie dieu menu open, press **N** to open the hearts window.
3. **Left / Right** to change weapon, **Up / Down** to choose a heart, **Confirm** to equip or unequip it.
4. **I / K** scroll long descriptions. **Esc** or **N** closes the window.

**Check your hearts anywhere:** open the inventory, go to the **weapons tab**, select a weapon and press **N**. From here you can read what each heart does, but you can only equip them at a prie dieu.

## Included hearts (Mea Culpa)

| Heart | Bonus | Drawback |
|---|---|---|
| Heart of Oils | +30% Mea Culpa damage | You take double damage |
| Smoking Heart of Incense | +100% Prayer damage and +5 seconds to time-based Prayers | Prayers cost twice as much Fervour |
| Brilliant Heart of Dawn | You keep the dodge speed after dodging (ground and air) | You take double damage |

## Customization

Everything about hearts and the prie dieu figure can be changed without touching code. See the **[Wiki](../../wiki)**:

- [Creating hearts](../../wiki/Creating-Hearts)
- [Images and animation](../../wiki/Images-and-Animation)
- [Effects reference](../../wiki/Effects-Reference)
- [Prie dieu figure](../../wiki/Prie-Dieu-Figure)
- [Configuration](../../wiki/Configuration)

## Planned

- Hearts for the other weapons: incenses for Veredicto, hilts for Sarmiento & Centella, rosaries for Ruego al Alba and chains for Embrujo.
- Hearts as items found in the world.

## Credits

- Mod by **Arere800**
- [Modding API](https://github.com/BrandenEK/BlasII.ModdingAPI) by BrandenEK (thanks to Damocles for the help)
- Prie dieu figure based on artwork by Jesús Campos Jiménez
