# Native multiplayer

The playable desktop modes are competitive taxi shifts and Rush Hour Heist. The product lobby is in the RetroNeonCabShell multiplayer screen. The separate multiplayer_lobby scene is legacy.

## Hosting and joining

Choose Host Raid for a cooperative match or use the ordinary Host action for a competitive shift. Joiners use the same address field for both. The host specifies the mode and shares it with the world seed. The default ENet port is UDP 7000. Command-line equivalents are `--host --raid` and `--join=127.0.0.1`. Use matching builds because the reliable state format now includes the raid snapshot.

## Rush Hour Heist

The host waits for a second ready driver. Up to four drivers including the host can play. Each wave starts with a countdown and allows 120 seconds for team earnings. Each break lasts 20 seconds. Personal contributions accumulate across waves. Team cash resets at each wave.

| Wave | Dollars per driver | Server-controlled rivals |
| --- | ---: | --- |
| 1 | 1,800 | Two Hustlers and two Enforcers |
| 2 | 2,600 | Two Enforcers, two Gunners and a Metro Interceptor |
| 3 | 3,500 | Two Enforcers, two Gunners and a 350 HP gold Enforcer |

Fares and wreck bounties count toward the quota. Wrecking a rival within 15 metres of a teammate carrying a passenger adds 50% bounty cash and XP. Reaching the third quota wins the raid. The team can win by meeting the quota while the boss is still active. A timeout or dropping below two drivers ends the attempt. The results screen ranks cash contributions.

Victory grants a clear, 150 Contraband Tech, 500 XP, the Syndicate Slayer badge and a raid cosmetic. A completed collection yields salvage. A client joining an already finished match does not earn that victory.

## Verification

Run `pwsh -File tools/test_raid_local.ps1 -Godot $env:GODOT` after building and importing the game. The runner launches two headless ENet processes with separate records under artifacts/harness. It checks replicated passengers and AI, simulates lethal damage for one bounty each wave and directly credits the remaining quota on the host. It checks both timed breaks and both saved profiles. This does not exercise manual driving, WAN connectivity or four independent players.
