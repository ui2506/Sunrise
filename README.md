# Sunrise

SCP:SL server-side anti-cheat that actually works.

Created to prevent common exploits and add server authority where the base game lacks it.

[![Downloads](https://img.shields.io/github/downloads/ui2506/Sunrise/total?label=Downloads&color=333333&style=for-the-badge)](https://github.com/ui2506/Sunrise/releases/latest)
[![Discord](https://img.shields.io/discord/1277301350828478525?style=for-the-badge&logo=discord&logoColor=f9f9f9&label=Discord&color=5865f2)](https://discord.gg/9nAaRVNCq3)

## Full Documentation

- [🇬🇧 English](./.github/localization/README-English.md)
- [🇷🇺 Русский](./.github/localization/README-Russia.md)

## What Sunrise Breaks & Detects

**Prevented / Broken:**
- Silent Aim, Spinbot & fake rotation (Server-Side Backtrack)
- Wallhack / ESP for players, spectators & pickups (Room & Raycast Anti-Wallhack)
- Picking up items through walls and FastPickup (Pickup Validation)
- Tesla Gate damage bypass (Server-Side Tesla Damage)
- Door, locker & elevator manipulation without looking (`DoorInteractionValidation`)
- Handcuffing players through walls (`HandCuffValidation`)
- SCP-3114 item use & handcuffed inventory exploits

**Detected (with configurable warnings, actions, staff reports & Discord webhooks):**
- BigStep (`AntiBigStep`)
- NoRecoil (`AntiNoRecoil`)
- FastPickup (`PickupValidation`)
