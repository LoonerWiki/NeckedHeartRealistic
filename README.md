# Necked Heart Realistic 1.0.1

<img align="right" src="Unity/NeckedHeartRealistic.png" width="88" alt="Pink heart with the REAL badge">

An extra heart balloon for **Balloon Pump Simulator** (a more realist version). The balloon starts at **2%** (since empty it would flat and the goal was not to start from a flat shape, it might be a good exercise for the future). The shape changes from pseudo-heart to what more closely resembles a heart balloon. When the body is fully inflated, the neck starts to form that inflates gradually up to the rim.

![The five sections inflating from the body toward the fixed rim](docs/segmented-tube.png)

## Install and play

1. Use the Unity Mono game with [BepInEx 5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) installed. Close the game.
2. If upgrading, remove the previous Realistic DLL first. Extract the **Plugin ZIP** into the game directory, or copy `NeckedHeartRealistic.dll` into the active `BepInEx/plugins/` folder.
3. Start the game with your modded launcher. Press **Z** and choose the pink heart with the **REAL** badge. You can also pass `-heartNeckRealistic` at launch.

Use the **magic wand before the balloon pops** to pump past full. The body and neck keep growing while the rim stays fixed. The gauge stops at full and hides any extra fill. Each new balloon needs its own wand tap.

Realistic keeps its existing color, gloss, opacity and print settings. It works independently. With **Necked Heart** installed, the order is **Heart → Necked Heart → Heart neck balloon Realistic**. To uninstall, close the game and remove only `NeckedHeartRealistic.dll`.

Tested on native Linux x64 with Unity 6000.5.4f1 Mono and BepInEx 5.4.23.6. Windows gameplay is unverified.

If the balloon is missing, check `BepInEx/LogOutput.log` for `Added Heart neck balloon Realistic`. The tested game build uses these settings in `BepInEx/config/BepInEx.cfg`:

```ini
[Preloader.Entrypoint]
Assembly = UnityEngine.CoreModule.dll
Type = SceneManager
Method = Internal_SceneLoaded
```

## Build and test

On Ubuntu 24.04, run these commands from the repository root. The build downloads the required references, so you can compile the plugin without installing the game.

```bash
sudo apt-get install mono-devel curl unzip
bash build.sh
```

The build embeds the [picker icon](Unity/NeckedHeartRealistic.png) and the included shape data (`Unity/necked-heart.bin`) in `out/NeckedHeartRealistic.dll`. Players only need the DLL. The build verifies the BepInEx and Unity downloads with SHA-256 and uses [compile-only game declarations](.github/refs/Assembly-CSharp.cs). The [GitHub Actions workflow](.github/workflows/build.yml) packages the plugin and uploads a ZIP and its SHA-512 checksum to the run's **Artifacts** section.

To build offline with a local game installation, set `GAME` to the game directory and `RUNTIME` to the directory containing `BepInEx/core/` and `libdoorstop.so`. Both paths can point to the same installation.

```bash
GAME="/path/to/BalloonPumpSimulator"
RUNTIME="/path/to/BepInEx_linux_x64"
bash build.sh ./out "$GAME" "$RUNTIME"
```

To test the plugin in the game, install the built DLL as described above. Choose **Necked Heart** with the **REAL** badge, inflate it until the neck extends, then let air out and check that the balloon returns to its starting shape.

## Support and contact

If you enjoy what you see here and would like to support me, you can use these links to donate to me: [Ko-fi](https://ko-fi.com/lnrwk), [Buy Me a Coffee](https://buymeacoffee.com/loonerwikif), or [PayPal](https://paypal.me/loonerwikisupport). Thank you for your consideration, and I do hope you enjoy what I did.

<p align="center">
  <img src="Wiki%20tan%20Money.webp" alt="Wiki-tan with money" width="256">
</p>

**Contact LoonerWiki:** [GitHub](https://github.com/LoonerWiki) · [X](https://x.com/loonerwiki) · [Bluesky](https://bsky.app/profile/loonerwiki.bsky.social) · [Telegram channel](https://t.me/loonerwiki) · Discord: `loonerwiki`
