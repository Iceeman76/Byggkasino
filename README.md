<div align="center">
  <img src="assets/byggkasino-social-preview.png" alt="Byggkasino logo with the two of spades and ten of diamonds" width="1040" />
</div>

# Byggkasino

Byggkasino is a Swedish fishing card game for two to four players. Capture cards, build combinations for later turns, and compete individually in a match to 16 points. Play against the computer or let the computer players play the entire match.

## Run the game

You need the .NET 11 SDK.

```powershell
dotnet run --project Byggkasino.Web
```

Open the game table and choose the number of players and whether you want to play yourself. Choose **Stormästare**, **Mästare**, **Nybörjare**, or **Fuskare** for each computer player. Choose **Långsam**, **Normal**, **Snabb**, or **Direkt** to set the pace of dealing and computer moves. **Direkt** skips the deal animation and computer move previews. The browser remembers your choice. [Local game table](http://localhost:5177)

The interface is in Swedish. Select a hand card and the table cards or builds you want to use, or drag the hand card onto the table. Double-click a hand card to capture with it or choose between its possible captures. When that card has no legal capture, double-click or use the empty slot to lay it out. Select **?** beside **Handen** to see a suggested move from **Stormästare**. **Ångra drag** undoes your latest move and any computer responses before the next deal starts.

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

Play exactly one card from your hand. You may capture or make a legal build. You may leave the played card face up on the table without building if that card has no legal capture, even when another card in your hand can capture.

#### Capture

- When capturing, take every group you can add to the capture. A seven must take both a loose seven and a separate three plus four if both are on the table. If groups overlap, choose between them. Each table card can belong to only one group.
- Loose cards and builds can belong to the same capture group. A king can take **2 × 4** and a loose five together. The whole build counts as eight in the combination.
- A build with several parts can also be taken on its own by matching one part or the total. For example, a six or a queen can capture **2 × 6**. A capture always takes the entire build.
- Put the played card and everything it captured in your own pile.

#### Build

- A simple build is one group of cards with a declared value. A build with several parts has the same value in every part. For example, play a nine on two loose aces and a jack to make **2 × 11** with a jack as cover.
- Keep a card on hand whose capture value matches the declared value whenever you create, raise, or leave one of your builds on the table. An opponent can capture or build on it too.
- Raise a simple build by adding cards to reach the new value. Your played card can go into that group or form another group of the new value. For example, add a loose six to a ten build and play a three with a loose king to make **2 × 16** if you keep Storan in hand.
- To raise a double build, add your played card to one part and a loose table card of the same building value to the other. For example, two aces can raise **2 × 13** to **2 × 14** if you keep another ace in hand.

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

Open **Strategilabb** to run a tournament between two to four selected strategies. Choose individual deals or full matches to 16 points. All selected strategies play together with shuffled seats. Tied leaders split the win in a single deal. Enter a random seed to repeat a run.

The strategy lab compares and trains strategies on individual deals or full matches to 16 points. Choose starting weights from **Stormästare**, **Mästare**, **Nybörjare**, the current weights, or all zeros. The optimizer varies nine weights against **Stormästare**. It keeps the best-scoring generation as the trained strategy and validates it in the chosen format on a separate set with twice as many games per seat. You can adjust how strongly the computer avoids leaving a sweep, import or export strategy JSON, and save a strategy for use at the game table.

Regular strategies use visible cards, their own hand, and cover values opponents have revealed by building to estimate capture and sweep risks. They remember those cover values after a build leaves the table and account for them when estimating which unseen cards can be in the next player's hand or still in the deck. **Fuskare** sees opponents' current hands and searches legal moves through the current packet. It uses actual scores at the end of the deal and estimates the position when cards remain to be dealt. It keeps the result from the deepest completed search within a node budget. The computer limits its candidate search on unusually large tables. The rules engine checks manual moves against the full table.

| Project | Contents |
| --- | --- |
| `Byggkasino` | Card game rules, match engine, computer strategies, and training |
| `Byggkasino.Web` | Blazor WebAssembly game table and strategy lab |
| `Byggkasino.Tests` | NUnit and bUnit tests |
| `Simulator` | Reproducible strategy comparisons, genetic training, and benchmarks |

```powershell
dotnet test Byggkasino.slnx -c Release
dotnet run --project Simulator -c Release -- compare 2 200 42
dotnet run --project Simulator -c Release -- cheater 2 500 42
dotnet run --project Simulator -c Release -- train 4 120 42 12 evolved-strategy.json
dotnet run --project Simulator -c Release -- benchmark 3 400 42
```
