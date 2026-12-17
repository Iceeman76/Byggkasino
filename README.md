# Byggkasino

Byggkasino is a Swedish fishing card game for two to four players. Capture cards, build combinations for later turns, and compete individually in a match to 16 points. Play against the computer or let the computer players play the entire match.

## Run the game

You need the .NET 11 SDK.

```powershell
dotnet run --project Byggkasino.Web
```

Open the game table and choose the number of players, whether you want to play yourself, and a strategy for each computer player. Turbo shortens the pauses between computer moves. [Local game table](http://localhost:5177)

The interface is in Swedish. Select a hand card and the table cards or builds you want to use, or drag the hand card onto the table. Use the empty slot or double-click a hand card to play it without capturing or building. **Ångra drag** undoes your latest move and any computer responses before the next deal starts.

## Rules

### Setup and dealing

Use a standard 52-card deck. Before the first deal, each player draws a card. The highest card deals, with aces high. Players tied for highest draw again. The player to the dealer's left starts, and play continues clockwise.

At the start of each deal, each player receives four cards and four more are placed face up on the table. When everyone has played all four hand cards, each player receives another four from the remaining deck. The table carries over between these rounds. The deal ends when the deck and all hands are empty. The dealer rotates clockwise between deals.

### Card values

| Card | On the table or in a build | When played from hand to capture |
| --- | ---: | ---: |
| Ace | 1 | 14 |
| Two of spades (*lillan*) | 2 | 15 |
| Ten of diamonds (*storan*) | 10 | 16 |
| Other number cards | Face value | Face value |
| Jack, queen, king | 11, 12, 13 | 11, 12, 13 |

The Swedish card faces show **E**, **Kn**, **D**, and **K** for ace, jack, queen, and king.

### Taking a turn

Play exactly one card from your hand. You can capture table cards, make or extend a build, or leave the played card face up on the table. You may play a card to the table even when it could capture, as long as you keep the cover cards for any builds you leave behind.

#### Capture

- Take a loose card or a group of loose cards whose values add up to the capture value of your hand card. A seven can take a loose seven and also a separate three plus four in the same turn. Each table card can belong to only one group.
- Loose cards and simple builds can belong to the same capture group. A jack can take a seven build and a four build together, or an eight build and a loose three.
- A build with several parts is captured as a unit. You can match either the value of one part or the total value of all its parts. For example, a **2 × 6** build can be taken with a six or a queen.
- Put the played card and everything it captured in your own pile. By default, you can choose which eligible cards or groups to take. Enable **Ta alla möjliga grupper vid fångst** to require every group that can be added to a capture. If possible groups overlap, choose between them. Playing a card to the table and building are still allowed.

#### Build

- A simple build is one group of cards with a declared value. A build with several parts has the same value in every part. For example, playing a seven on a loose seven can make **2 × 7** if you keep another seven as cover, or a simple **14** if you keep an ace as cover.
- Keep a card on hand whose capture value matches the declared value whenever you create, raise, or leave one of your builds on the table. An opponent can capture or build on it too.
- Raise a simple build by adding your played card and any loose table cards needed to reach the new value. For example, add a seven and a loose ace to a five build to make thirteen. A loose king can form a second part, making **2 × 13**, if you keep a king in hand.
- To raise a double build, add your played card to one part and a loose table card of the same building value to the other. For example, two aces can raise **2 × 13** to **2 × 14** if you keep another ace in hand. You can also extend an existing build by adding another part of the same value. A single *storan* covers both parts of a **2 × 16** build such as nine plus seven and ten plus six.

### Sweeps and the end of a deal

A capture that empties the table is a sweep, called a *tabbe*. When every player has at least one outstanding sweep, one sweep per player is cancelled. Sweeps that remain at the end of the deal are worth one point each.

After the final turn, any cards left on the table go to the last player who captured. If nobody captured during the deal, the dealer receives those cards. The cards count toward the usual scoring categories.

### Scoring and winning

| What you captured | Points |
| --- | ---: |
| Most cards | 1, plus any carried-over points |
| Most spades | 2 for the sole leader |
| Ten of diamonds (*storan*) | 2 |
| Two of spades (*lillan*) | 1 |
| Each ace | 1 |
| Each uncancelled sweep | 1 |

If players tie for most cards, the bonus carries over and increases by one for the next deal. A 26–26 split makes the next card bonus worth two points. Another tie increases it to three. Once a player wins the bonus, it resets to one for the following deal.

Score each deal in full. The sole leader wins once they have at least 16 points. If the lead is shared, play another deal.

## Strategy lab and simulator

Open **Strategilabb** to run a tournament between two to four selected strategies. Every strategy plays in every match to 16 points, with seats shuffled before each match. The standings show wins, win share, and average points. Enter a random seed to repeat a run.

The strategy lab also compares and trains strategies on individual deals. The optimizer varies nine weights and validates the result on a separate set of deals. You can adjust how strongly the computer avoids leaving a sweep, import or export strategy JSON, and save a strategy for use at the game table.

The capture rule is shared by the game table and strategy lab. Pass `--complete-capture` to the command-line simulator to use it for comparisons, benchmarks, or training.

The computer uses visible cards and its own hand to estimate capture and sweep risks. Its search limits the candidate moves on unusually large tables. The rules engine checks manual moves against the full table.

| Project | Contents |
| --- | --- |
| `Byggkasino` | Card game rules, match engine, computer strategies, and training |
| `Byggkasino.Web` | Blazor WebAssembly game table and strategy lab |
| `Byggkasino.Tests` | NUnit and bUnit tests |
| `Simulator` | Reproducible strategy comparisons, genetic training, and benchmarks |

```powershell
dotnet test Byggkasino.slnx -c Release
dotnet run --project Simulator -c Release -- compare 2 200 42
dotnet run --project Simulator -c Release -- train 4 120 42 12 evolved-strategy.json
dotnet run --project Simulator -c Release -- benchmark 3 400 42
```
