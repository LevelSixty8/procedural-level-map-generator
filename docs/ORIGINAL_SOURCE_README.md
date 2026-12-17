# Directive Zero · Tower 5.0

The standalone C# prototype generates and plays **Brother Sections**, **Buffers**, and **Mee Maw’s floor**. Start any profile with a seed or take the exits through the connected Tower run. The Brother and Buffer maps climb from Entry at the bottom. Mee Maw opens into a bidirectional network.

## Run the map

Install the .NET 8 SDK and run this command from the extracted project folder.

```sh
dotnet run --project ConsoleApp -- serve
```

Open <http://localhost:8765/> and choose a profile, seed, and party size. Select a node to inspect it, then use **Move** to commit. The viewer highlights legal links and offers encounter actions.

## Security checkpoints

Enter a Security node and open its terminal. The default checkpoint requires **15 level clears in five sets of three**. Each set begins with the **minigame name and short line-by-line instructions** (no set-number heading). Confirm the instructions before play, complete three successive bouts of **the same minigame family**, then read the rules for the next set. Between bouts, press **Space** or click **Next bout**. All three bouts keep their game type and difficulty but use different seeded variations.

A seeded shuffle draws five **different** minigame families from Code Parsing, Antivirus, Timing, Terminal Relay, File Skimming, and Command Entry. The first two sets use Standard, while later sets may use Hard. The sixth game remains in the pool for other seeds or checkpoints. One Code Parsing question or Command Entry prompt counts as a bout; the other games count one complete board, timing trial, relay route, or file batch.

Every game displays its objective in the terminal's top header. File Skimming uses **Accept signed files with (A)** and **Reject blocked files with (R)**, with a larger active file/receipt display. Code Parsing now includes subtraction, multiplication, integer division, variables and conditions. Antivirus includes seed-placed blocked squares with connected paths and a slightly slower predictive virus. Terminal Relay includes seeded gaps, pillars and firewall layouts; touching a firewall returns the player to the starting terminal. The current set and bout are visible. Each Security node can set its own `securityQuota` (default 15). Authored quotas are grouped in threes; a quota not divisible by three ends with a shorter final set. Buffers use the preceding Brother's difficulty profile.

The checkpoint banks completed levels if you return to the map, even partway through a set. Reopening starts the current unfinished level from its seed. The terminal issues a local four-digit key after the quota. Enter the key on the checkpoint keypad to clear the node and open its existing outgoing links. To author a different quota for a specific Security node, set its `securityQuota` in a fixture or pass `securityQuota:` to the node constructor. The previous 20-clear replay sequence is a separate rules version; record a new replay for this draft.

The browser plays the terminal trials in the standalone map. Local completion receipts exercise the checkpoint state transitions. Unity room hazards and multiplayer operator ownership belong to the game runtime integration.

On Mee Maw’s floor, clear three Overrides to unlock the final gate. Select the gate from an approach and choose **Enter final prep** to commit. Full clear also requires every ordinary activity. The final prep service node has a Shop, a Tinkerer, and **Tower Rewards** for each eligible player. In the local draft, use **View as player** to test individual reward claims before entering the boss encounter.

## Export, replay, and check

```sh
dotnet run --project ConsoleApp -- export 593 1 6 brother.json
dotnet run --project ConsoleApp -- export 593 1 6 buffer.json buffer
dotnet run --project ConsoleApp -- export 593 2 6 summit.json mee-maw
dotnet run --project ConsoleApp -- replay tower-replay.json
dotnet run --project ConsoleApp -- check
```

The export arguments are seed, party size, normal attempt budget, output path, and optional profile. An attempt budget of zero exercises fallback. The viewer’s **Download developer replay** exports each visited section, fingerprints, and committed actions. The replay command regenerates the same sections and reapplies the actions.

## Code boundaries

- `Core/` is the C# 8 logic for seeded generation, validation, traversal, and section transitions. It targets .NET Standard 2.1.
- `ConsoleApp/` handles JSON, local HTTP, and the clickable viewer. Use one walkthrough at a time per host.
- `ConsoleApp/Fixtures/` contains the corrected Brother graphs for seeds 593 and 67, Buffer Variant 02, and Mee Maw Draft 11.

Brother Sections share their generator and vary from 13 to 17 depths. The viewer gives Security and Logistics separate presentation cues. Mee Maw generation uses a Draft 11 scaffold with seeded size, encounter placement, and a variable gate approach. Other encounters, merchant stock, and reward offers are placeholders for this map prototype.
