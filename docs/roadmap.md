# Lights Out Roadmap

The first release contains the complete game with one real track, Monza. More tracks and seasons are added later as data and assets, without changing the game's rules.

The order is: project setup, accounts, technical cleanup, the visual identity, admin and game data, then driving, then racing.

## First release

Each row is one Spec Kit feature with its own spec, plan, tasks and pull request.

| # | Feature | What becomes possible | Depends on |
|---|---|---|---|
| 001 | Project setup | Start, test and check the whole project from an empty repository | - |
| 002 | Accounts | Sign up, log in and reset a password by email; the web app also gets security headers | 001 |
| 003 | Profile and account deletion | Change display name and password, and delete the account | 002 |
| 004 | Technical cleanup | Pull request checks take under 10 minutes, the API is easy to extend, and there are fewer tests | 003 |
| 005 | Visual identity | The web pages get the look of a racing game | 004 |
| 006 | Admin | Create the first admin, give and remove the ADMIN role, and manage users | 002 |
| 007 | Game data | Browse teams, drivers, the 2026 calendar and circuits; admins can edit them | 006 |
| 008 | Start a season | Choose a driver, join that driver's team and see its budget | 002, 007 |
| 009 | Drivable car | Drive the chosen team's car on flat ground, with every value recorded | 008 |
| 010 | Test circuit | Drive timed laps with sector times on a short made-up track | 009 |
| 011 | Monza | Drive timed laps on the real circuit | 010 |
| 012 | Telemetry and lap analysis | Keep every lap, review its data and compare laps | 010 |
| 013 | Tyres, fuel and damage | Manage wear, weight and repairs while driving | 010 |
| 014 | Car setup | Change the car, then compare results before and after the change | 012, 013 |
| 015 | Bots | Race against a full grid with different skill levels | 011, 013 |
| 016 | Race weekend | Drive optional practice, qualifying and the race, with pit stops and penalties | 014, 015 |
| 017 | Race analysis | Review stints, pit stops, positions and pace after a race | 012, 016 |
| 018 | Season results | Earn points, follow the standings and get next season's budget | 008, 016 |
| 019 | Multiplayer | Share a race weekend with other players | 016 |

The first drafts of the stories for 003 and of the roles in 006 are in `specs/002-accounts/spec.md` at commit `92942a2`. Old specs use the numbers of their time.

**Milestones: the first deployments.** The order was decided on 2027-01-01:

1. First 005.
2. Then a private development environment.
3. Then the public production environment. From then on, every later feature is published as it is finished.

Each of the two environments gets its own short spec, without a number in the table.

```mermaid
flowchart LR
  F001[001 Project setup] --> F002[002 Accounts]
  F002 --> F003[003 Profile and account deletion]
  F003 --> F004[004 Technical cleanup]
  F004 --> F005[005 Visual identity]
  F002 --> F006[006 Admin]
  F006 --> F007[007 Game data]
  F002 --> F008[008 Start a season]
  F007 --> F008
  F008 --> F009[009 Drivable car]
  F009 --> F010[010 Test circuit]
  F010 --> F011[011 Monza]
  F010 --> F012[012 Telemetry and lap analysis]
  F010 --> F013[013 Tyres, fuel, damage]
  F012 --> F014[014 Car setup]
  F013 --> F014
  F011 --> F015[015 Bots]
  F013 --> F015
  F014 --> F016[016 Race weekend]
  F015 --> F016
  F012 --> F017[017 Race analysis]
  F016 --> F017
  F008 --> F018[018 Season results]
  F016 --> F018
  F016 --> F019[019 Multiplayer]
```

## Telemetry

Analysing data to drive faster is a core part of the game:

```mermaid
flowchart LR
  A[Drive] --> B[Review the data]
  B --> C[Change the setup]
  C --> D[Drive again]
  D --> E[Compare before and after]
  E --> B
```

Recording starts with feature 009. Each later feature adds its own values:

| Feature | Values added |
|---|---|
| 009 | Speed, throttle, brake, steering, gear, engine speed, position, forces, wheel speed and slip, suspension travel, wheel load, assists |
| 010 | Lap, sector, distance around the lap, track limits, surface under each wheel |
| 013 | Tyre type, temperature, pressure and wear for each wheel, brake temperature, fuel, energy use, damage by part |
| 014 | The exact setup used |
| 016 | Race position, gaps, pit stops, flags, penalties, weather and track temperature |

Rules for stored data:

- The player's car records all values 60 times per second. Other cars record a smaller set, 10 times per second.
- Every lap stores the car setup, simulation version and track version that produced it, so that comparisons are fair.
- Lap and stint summaries are stored in the database. The detailed data is stored as compressed files.
- Data is uploaded after each lap. If the connection fails, it is kept in the browser and sent later.
- Players can download their own data. Only the player can see it unless they choose to share it.

## Assumptions to confirm

Before 012:

- All detailed data is kept for the current season. From older seasons, the game keeps every summary but detailed data only for best laps and races.

Before 018:

- The calendar holds all 22 rounds of 2026. Monza is playable, and the others are shown as not yet available.
- The championship counts only playable rounds, so the first season has one race. An admin can add more Monza rounds.
- Budgets for the first season follow the real 2026 constructors' order, mapped to fictional teams.

## Later

A later spec collects what the finished specs left out: the "out of scope" items of 001 to 005 and the cases in [dropped-tests.md](../specs/004-technical-cleanup/dropped-tests.md).

- Google login
- Facebook login, once Meta's requirements are clear
- Two-step login, at the latest before there is more than one admin
- Styled emails, a video on the home page and game content on the home page (out of scope for 005)
- Perhaps smaller font downloads (out of scope for 005)
- A short demo drive without an account
- More tracks, one spec for each
- More seasons and languages
- A language choice in the profile, together with the second language
- Steering wheels and changing weather
- iOS and Android apps
