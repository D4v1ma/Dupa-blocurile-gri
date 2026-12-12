# După Blocurile Gri

*Behind the Grey Blocks*: a life game set in Brașov, Romania, made in Unity 6.7 LTS.

You arrive at the railway station with a suitcase and 180 lei. You find work, pay the întreținere, take the 4 bus to Răcădău, ride the cable car up Tâmpa, and slowly make a life between the communist blocks and the old town under the mountain. Every time you log in, the city has changed a little: new blocks go up in places nobody cares about, and the local news reports on them.

The whole game is generated from code: terrain, streets, blocks, people, cars, textures, weather and light. The repository has no binary assets to download.

## Modes

- **Story**: nine chapters, from *The Return* to *The Junii of Brașov*. You find your first job, take part in a block meeting, get through a Carpathian winter and decide what kind of person you become. Three save slots.
- **Sandbox**: the whole city with your own rules. Every job is open and you start with a car. You can switch on infinite money, freeze or speed up time, pick the weather, set traffic and pedestrian density, unlock all qualifications, and have new buildings appear every game hour.
- **Online**: other players share the same Brașov.
  - Take jobs from a shared job board and earn money that the server keeps for you.
  - Call other players by name with real voice chat, text them, or send them money.
  - Chat, use emotes, and see each other's cars and the new buildings.
  - Host a game from the main menu, join servers found on your network, or run the dedicated server.

## Life in Brașov

- **47 jobs at real-style places** (businesses are fictional):

  | Area | Jobs |
  |---|---|
  | Food | barista, waiter, cook, pretzel baker, chimney cake (kürtőskalács) vendor |
  | Retail | cashier, market vendor |
  | Nightlife | bartender, DJ |
  | Health | pharmacy assistant, paramedic, nurse |
  | Delivery | parcel courier, food delivery rider, postman |
  | Transport | taxi, bus and truck driver |
  | Public services | waste collector, street sweeper, parking warden, police officer, firefighter, security guard |
  | Outdoors | Salvamont mountain rescuer, forest ranger, ski instructor at Poiana Brașov, fitness trainer |
  | Trades | construction worker, crane operator, electrician, plumber, painter, car mechanic |
  | Industry | factory worker, aircraft technician |
  | Office | software developer, call-centre agent, real estate agent |
  | Media | journalist, photographer, content creator |
  | Tourism | hotel receptionist, tour guide, cable car operator |
  | Education | teacher |

  Jobs have shifts, work vehicles, routes, small skill games (till, wiring, typing, repairs and more), tips, ranks and promotions. Some need a qualification first: a C/D licence, a medical or teaching degree, first aid, crane, ski or guide certificates, or police academy.
- **News and new buildings at every login**: construction sites appear on empty lots and in unimportant corners of the city. They grow floor by floor over your next logins and are then sold by a developer at a price per m² you can buy at. The local paper writes about them, along with the weather, events, the Junii parade, prices and your own exploits.
- **Phone**: contacts, calls, messages, a jobs app, news, a bank app with bills and history, bus lines, a camera and gallery, weather, and a story diary. People in your life call you: family, the block administrator, your boss. You can call a taxi, order food, call a tow truck or ring 112.
- **Money and needs**:
  - Cash and bank account; monthly rent, întreținere, utilities and phone bills; fines.
  - Hunger, energy, mood, health and hygiene; food from covrigi to sarmale.
  - Sleep, showers and a home of your own.
- **Getting around**: walk, run, drive your own car, take the buses (real stops and lines), the cable car to Tâmpa, or a taxi. Traffic and pedestrians react to you.
- **Weather and seasons follow the real calendar**: snow in winter, rain in spring, fog and thunderstorms, and a day–night cycle with the real sunrise and sunset for Brașov.

## Optional 18+ content

The game has a dark side that is **off by default**: street gangs, drug dealing, car theft, robberies, pickpocketing, bribes, police chases and a wanted level. To turn it on, confirm you are 18 or older in *Settings ▸ Game*. Each story or sandbox save chooses it when it is created, and online servers must allow it as well. Crime has consequences: heat, arrests, fines, jail time and confiscation. The rest of the game is complete without it.

## Graphics

- **Rendering**: built-in render pipeline with deferred shading, linear colour and HDR. Unity 6.7 still supports this pipeline but has deprecated it, and Unity 7 removes it.
- **Materials**: custom physically based shaders. Wetness, puddles and snow build up on surfaces with the weather, and every texture is procedural.
- **Sky and terrain**: a procedural sky with sun and moon, two layers of drifting clouds, stars at night and lightning. The terrain is shaped like the real valley, Tâmpa and the hills around it.
- **Post-processing** (Post Processing v2): ambient occlusion, screen-space reflections, eye adaptation, bloom, motion blur, colour grading, film grain, and FXAA, SMAA or TAA.
- **Weather and quality**: rain, snow and fog particles. Quality presets go from Low to Ultra, and every setting can be changed in *Settings ▸ Graphics*.

## Getting started

1. Install **Unity 6000.7.0f1** (Unity 6.7 LTS) from Unity Hub, with build support for your platform.
2. Clone this repository and open its folder as a project in Unity Hub. Unity loads the Input System, which ships with the editor in 6.7, and the Post Processing package.
   - Post Processing shows a one-time notice that the package is deprecated. Dismiss it; the game still uses it with the built-in render pipeline.
3. On first open, the editor runs **Brasov ▸ Setup Project** by itself. You can run it again at any time. It does the following:
   - offers to switch input handling to the Input System, because 6.7 deprecates the old Input Manager. Choose **Switch and restart**; the game works with either;
   - turns on linear colour and run-in-background;
   - creates the startup scene `Assets/Brasov/Scenes/Brasov.unity` and puts it first in the build list;
   - adds gamepad axes for the old Input Manager;
   - creates `Assets/Brasov/Resources/BrasovRenderAssets.asset`, which keeps post-processing and fallback shaders in player builds.
4. Press **Play**. The city builds behind the loading screen, and then the main menu opens over a flyover of Brașov at today's date.

The game sets itself up from code once any scene loads, so the scene stays empty in the editor: look at the Game view while playing.

### If something looks wrong

- **No ground, or the world looks broken**: press **F3** while playing. The last line is the render report: pipeline, colour space, shaders, post-processing, the ground check and the quality preset. The same line is in the Console, starting with `[Brasov] Render:`.
- **The ground check**: at start-up the game renders a tiny test image of the terrain. If the terrain does not show up, it tries another terrain shader and finally uses simple ground meshes, and tells you.
- **Washed-out colours**: the project must use linear colour. Run **Brasov ▸ Setup Project**.
- **Low detail**: raise the quality preset in *Settings ▸ Graphics*. Grass is drawn from Medium up.

### Controls

| Action | Keyboard and mouse | Controller |
|---|---|---|
| Move / drive | W A S D | Left stick, RT / LT |
| Look | Mouse | Right stick |
| Run | Shift | LB / L3 |
| Jump · handbrake | Space | A |
| Interact · talk | E | X |
| Get in / out of a car | F | Y |
| Phone | Tab | D-pad up |
| Map | M | View |
| Inventory | I | |
| Horn · lights · siren | H · L · Q | L3 · D-pad right · RB |
| Camera view | C | R3 |
| Emotes | B | D-pad down |
| Chat · voice (online) | T · hold V | · D-pad left |
| Quick save · screenshot | F5 · F12 | |
| Pause | Esc | Start |

## Online play

- **Host from the game**:
  1. Open *Online ▸ Host on this computer…*, choose a name, player limit and time speed, and press *Start and join*.
  2. Players on the same network see your server in their list. Others can type your address.
  3. The hosted world is kept in the game's data folder between runs.
- **Dedicated server** (no Unity needed, any machine with .NET 8):

  ```bash
  dotnet run --project dotnet/BrasovServer -c Release -- --name "Server Brașov" --port 7777 --max 32
  ```

  | Option | What it does |
  |---|---|
  | `--dark` | Allows the 18+ content. |
  | `--data <folder>` | Where players, jobs and the world are saved. |
  | `--motd <text>` | The welcome message. |
  | `--time-scale <n>` | Game minutes per real second. |
  | `--seed <n>` | The world seed. |
  | `--no-lan` | Turns off network announcements. |

  Console commands: `help`, `status`, `say <text>`, `news <headline> | <text>`, `kick <name> [reason]`, `ban <name>`, `unban <name>`, `save`, `stop`.
- **Ports**:
  - TCP 7777 for the game.
  - UDP 7778 for discovery on the local network.
  - To play over the internet, forward TCP 7777 on the host's router.

## Building the game

Use **Brasov ▸ Build ▸ Windows / Linux / macOS** in the editor. You can also build from the command line:

```bash
Unity -batchmode -quit -projectPath . -executeMethod Brasov.EditorTools.Builder.BuildFromCommandLine -buildTarget StandaloneWindows64 -buildPath Builds/Windows
```

## Project layout

| Path | Contents |
|---|---|
| `Assets/Brasov/Core` | Engine-independent simulation: map data, city generator, terrain, economy, jobs, story, dialogue, news, crime, phone, saves, online protocol, server and client. Shared by the game, the dedicated server and the tests. |
| `Assets/Brasov/Runtime` | Unity code: boot and settings, rendering, atmosphere, world streaming, characters, vehicles, traffic and pedestrians, gameplay systems and all UI. |
| `Assets/Brasov/Editor` | Project setup and build tools. |
| `Assets/Brasov/Resources/Shaders` | Lit, cutout, sky and particle shaders. |
| `dotnet/` | `BrasovCore`: the core as a .NET Standard 2.1 library. `BrasovCore.Tests`: unit tests. `BrasovServer`: the dedicated server. `UnityCompileCheck`: compiles the Unity scripts against reference assemblies without the editor. |

## Development

The core and the Unity scripts are checked without the Unity Editor, and the same checks run in CI (`.github/workflows/ci.yml`).

```bash
dotnet test dotnet/BrasovCore.Tests
```

```bash
dotnet build dotnet/UnityCompileCheck/RuntimeCheckLegacy.csproj
```

The other compile checks cover the Input System path, editor-only code, post-processing and the editor tools: `RuntimeCheckInputSystem`, `RuntimeCheckInEditor`, `RuntimeCheckPostFx` and `EditorCheck`.

Coding rules:

- The code targets C# 9 and .NET Standard 2.1, which Unity 6.7 compiles.
- Code for older Unity versions sits behind version checks such as `#if UNITY_6000_3_OR_NEWER`; the compile checks build those older paths.
- Text the player sees is written in English and Romanian.

Full player builds in CI need a Unity licence. Add the `UNITY_LICENSE`, `UNITY_EMAIL` and `UNITY_PASSWORD` secrets and set the repository variable `UNITY_BUILD` to `true` to turn them on.

## A note on fiction

- **Real**: the streets, districts and landmarks of Brașov.
- **Invented**: every business, person, gang and story. Any resemblance to real people or companies is coincidental. Car brands are fictional too.
