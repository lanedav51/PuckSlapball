# Slapball

Arcade baseball in [Puck](https://store.steampowered.com/app/2994020/Puck/), at Frostline Park: a snowy small-town ballpark where the hockey stick is a bat, you pitch by holding left click, swinging the ball and letting go, and the fielders are snowmen. For build B1692. Two mods:

| Mod | Who needs it | What it does |
|---|---|---|
| `JyfrlsSlapballServer` | The server (or the host) | The park's colliders, the ball, hitting, pitching, fielding, innings and score |
| `JyfrlsSlapballClient` | Every player | Draws the park, bats, ball and snowmen; the batter's camera; the score and sounds |

A listen host needs both.

## Hosting

1. Build (below), then copy `dist/JyfrlsSlapballServer` into the server's `Plugins` folder. The dedicated server loads everything in there by itself.
2. Start the server. It turns into the ballpark on its own as soon as it's in warmup, and stays there.
3. Players copy `dist/JyfrlsSlapballClient` into their own `Puck/Plugins` and switch it on in the mods menu.

Once both are on the Workshop, put their ids in `server_config.json` instead, with the client one required, and joining players are given it:

```json
"mods": [
  { "id": "SERVER_MOD_ID", "isEnabled": true, "isClientRequired": false },
  { "id": "CLIENT_MOD_ID", "isEnabled": true, "isClientRequired": true }
]
```

## Playing

Join Red or Blue, and the menu comes up. Whoever's been there longest picks (the wheel, or left and right, changes what's picked; up and down go between rows; click plays), and M brings the menu back, twice if there's something on.

On a server with the mode switcher, its menu (F4) has the settings instead, and it says what's next (`Server/Hosted.cs`).

- **Game**: 1, 3, 5, 7 or 9 innings, and whether you start batting or pitching. With players on both sides, it's which side bats first.
- **Hitting**: Easy, Normal or Hard, for players only. Easy lets you swing well over or under the ball and still hit it; on Hard the bat's only as big as it looks, and the pitching's faster with more break.
- **Practice**: batting or pitching, for as long as you like.

With more than one of you there, whoever's choosing has 20 seconds (`MenuClock`), and then it starts as it was set up.
- **Challenge**: Home Run Derby (any swing that isn't a home run is an out, and you get ten) or Strikeout Challenge (ten batters, each better than the last). With more than one of you, you take turns. Your best is kept in `Slapball/records.json`.

In a game, five runs up after a full inning ends it early, and level at the end is a tie.

With only one side there, you play the Drifts, the computer's team, and it gets better as you do. Everyone starts rated 0 (Rookie); 250 is a Regular, 600 a Slugger, 1000 an All-Star. Better Drifts throw harder, break it more, change speeds and chase less. If the other side leaves mid-game, the Drifts finish it for them, unrated.

- **Batting**: you see it through your own eyes, with your head turned to the pitcher. Draw the bat back, then swing it through the ball with the mouse; up and down is the height. Timing is most of it: early pulls it, late pushes it, and too much of either is foul. Under it lifts it, over it is a grounder. The orange band is the sweet spot: hit it there and you hear and see it, and nowhere else has the power for a home run most of the time. The orange marks on the strike zone and the plate show where it'll come through from where you're standing, and move as you do. The screen says which you were. Movement keys move you in the box, and you stay where you stop, for the next pitch and your next time up too. Don't hold Look (right mouse): the game freezes your aim while you do.
- **Pitching**: choose a pitch with the scroll wheel: Heater (fast), Hammer (drops), Sweeper (breaks left), Tailer (breaks right) or Floater (slow). Then hold left click, swing the ball, and let go to throw. The choice sets the break and how fast it can go, how hard you swing sets the speed, and where your hand was at its fastest is where it's aimed. It takes the fastest of the last quarter second, so let go as you swing; let go of a still ball and it's a slow lob. Flat out is harder to place, and after 25 pitches in a game your arm starts to tire.
- **Bats**: the scroll wheel chooses yours between pitches: Small (easiest to hit with, a big sweet spot, less power), Regular, or Big (more power and reach, a tiny sweet spot). X switches which side of the plate you bat from, for the next pitch if there's one on its way.
- **Running**: hit it and you skate the bases yourself, until the play's over. You're turned towards first; then forward skates, left and right turn, and stop holds a base. The arrow and ring show the base to touch next, and go red when the throw's on its way there. Stop on a base and the play ends once they have the ball. Go for another and you can be tagged. Running through a base is safe, and you can turn back. Hold the game's Track button (left click unless you've changed it) and your eyes stay on the ball while you skate; it works for fielders too. Runners already on base move by themselves.
- **Plays**: outs are down to where the ball and the runner really are. At first, the ball has to get there before the runner. Past first, whoever has it at the base has to tag the runner. The infield throws to first, or ahead of the runner if that's too late, and the outfield throws in ahead of the runner. The Drifts run by the same rules, and weigh up whether to take another base. There are no double plays.
- **Turns**: the batting order holds still: join and you bat last, and nobody's swapped out in the middle of a count. Each side has its own pitchers, who change every inning. Join the side the Drifts are playing and you take over from them after this batter, with the score as it is.
- **Fielding**: seven snowmen cover the field, and anyone not pitching can run about and help: get your glove or yourself to the ball. Caught before it bounces is an out. Snowmen only catch what they can really reach: they take a moment to react, slide to where they can meet it, and it has to come within about a metre. They drop one now and then (watch for the mark over their heads). The camera chases the ball for the pitcher and the bench.
- **Getting about**: players and their sticks go straight through each other, so nobody's knocked over or blocked. The pitcher can shuffle along the rubber but can't leave the mound or jump.
- **The park**: a real one's shape: 325 ft down the lines, 375 in the alleys and 395 to centre, at the scale the screen gives distances in. Over the yellow line is a home run. A player's gets shown again, from the swing to over the wall, and nobody has to run it out; whoever hit it can click to skip.

## Commands

| Command | Who | What |
|---|---|---|
| `/ball pitch`, `/ball field` | Anyone | Take the mound for your side, or give it up |
| `/ball hand` | Anyone | Bat from the other side |
| `/ball rating` | Anyone | Your rating |
| `/ball level 500` | Admin or host | How good the Drifts are, from the next game; 0 keeps pace with the players |
| `/ball best` | Anyone | Your challenge records |
| `/ball on`, `off` | Admin or host | |
| `/ball menu` | Admin or host | Back to the menu |
| `/ball derby`, `/ball strikeouts` | Admin or host | Straight to a challenge |
| `/ball practice`, `/ball practice pitch` | Admin or host | Batting practice, or practise pitching |
| `/ball innings 5` | Admin or host | What the menu starts on |
| `/ball set BatPower 1.2` | Admin or host | Change any rule in `Slapball/server.json`, live |

The rules most worth playing with: `BatPower`, `AimAssist` (0 is pure contact physics), `HitHelp` (how much easier hitting is for players than for the Drifts, 0 to 1), `HeightHelp`, `Loft`, `BatForgiveness`, `Errors`, `Mercy`, `ExtraInnings`, `Computer`, `SnowmanSkill`, `SkateSpeed` (round the bases) and `MachineSpeed`. Players have `Slapball/client.json` for volume, the crowd's applause (`CrowdVolume`, 0 is none), snowfall and the camera (`FirstPerson` false bats from behind the plate).

It lives in warmup with the clock stopped and pucks removed. Starting a hockey game puts the rink back.

## Building

```sh
dotnet build Server/SlapballServer.csproj -c Release    # to dist/JyfrlsSlapballServer
dotnet build Client/SlapballClient.csproj -c Release    # to dist/JyfrlsSlapballClient
#   add -p:Install=true to copy it into your own Puck/Plugins too (close Puck first)
dotnet run --project tests -c Release                   # the physics and rules, outside the game
```

The checks play thousands of whole games to keep the scoring at two to four runs a side at every level; change the hitting and look there first.

`-p:TestBots=true` on the server project makes `SlapballServerTest`: two bots a side that play by themselves on a real dedicated server and log every pitch, hit and call. Never give that one to players.

## How it works

- `Shared/` is built into both mods. `Park.cs` is the park as numbers, `Flight.cs` the ball, `Contact.cs` bat on ball, `Pitching.cs` a swing into a pitch, `Scorebook.cs` the count and the score, `Play.cs` the fielders, the runner, the throws and who's out, `Computer.cs` the Drifts and the ratings, `Modes.cs` the challenges and the timing of the home run film, `Protocol.cs` the messages. Change the number in the message names if their layout changes.
- The ball isn't streamed. The server sends how it left the bat or the hand, and everyone flies it with the same code in the same 1/240 s steps. The snowmen are worked out the same way.
- Hits come from the real stick: the server sweeps the bat's line and the ball's path through each physics step together, then works out the collision from where they touched and how the bat was moving. No dice, except for a snowman dropping one and what the computer decides to do.
- The game's network clamps bodies to 25 m either side of centre ice and 50 m either end. The park's wider than that: the ball and the snowmen aren't bodies, so they go anywhere, but a player in the outfield stops at an unseen wall short of the corners.
- `Client/ParkModel.cs` builds the scenery from the same numbers the ball bounces off. There are no assets.

## Credits

Applause: ["Applause 2" by Sandermotions](https://commons.wikimedia.org/wiki/File:277021_sandermotions_applause-2.wav), CC0, trimmed and kept in the client mod as `Client/applause.pcm`. The other sounds are made in code.
