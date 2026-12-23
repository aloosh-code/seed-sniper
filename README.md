# Seed Sniper

A small Christmas-themed Windows app that buys the seeds you tick in the Roblox game Grow a Garden, each time the seed shop restocks.

It reads the shop from the screen and sends normal mouse input. It does not read or change Roblox's memory or files, and it only clicks while Roblox is the active window.

> **Ban risk:** no official rule on macros was found for this game, and some sites warn that macros can get an account banned. Check the game's Discord before using this.

## Use

1. In Grow a Garden, open the seed shop and leave it open.
2. Open `Seed Sniper.exe` and tick the seeds you want.
3. Press **Start sniping**.

F2 starts or stops, F3 closes the app. Don't use the mouse while it is buying.

After a game update, press **Scan shop**. It scrolls through the shop, adds new seeds and buys nothing.

## Robux protection

Before every click it checks that the spot is on the green cash button, with the purple Robux button beside it. If the buttons look different, for example after an update, it skips the seed. It also stops when anything covers the shop.

## Spending limit

Set in Settings, per restock. It counts the price on the button or the price on record in `source/Seeds.cs`, whichever is higher.

## Build

Needs only Windows, which includes the compiler:

```powershell
powershell -ExecutionPolicy Bypass -File source\build.ps1
```

Tests run in a simulated shop and send no input: `"Seed Sniper.exe" --test buy-100-100 result.txt`

## Status

Layout and colors come from two screenshots of the real shop. Buying has been tested only in the simulated shop. How a sold-out seed looks in the real game has not been checked.

## License

[MIT](LICENSE)
