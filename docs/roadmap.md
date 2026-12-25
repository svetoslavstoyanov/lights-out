# Lights Out Roadmap

The first release contains the complete game with one real track, Monza. More tracks and seasons are added later as data and assets, without changing the game's rules.

The order is: project setup, the web app and game data, then driving, then racing.

## First release

Each row is one Spec Kit feature with its own spec, plan, tasks and pull request.

| # | Feature | What becomes possible | Depends on |
|---|---|---|---|
| 001 | Project setup | Start, test and check the whole project from an empty repository | - |
| 002 | Accounts | Sign up and log in by email or Google, and manage a profile; the web app also gets security headers | 001 |
| 003 | Game data | Browse teams, drivers, the 2026 calendar and circuits | 001 |
| 004 | Admin | Manage users and all game data | 002, 003 |
| 005 | Start a season | Choose a driver, join that driver's team and see its budget | 002, 003 |
| 006 | Drivable car | Drive the chosen team's car on flat ground, with every value recorded | 005 |
| 007 | Test circuit | Drive timed laps with sector times on a short made-up track | 006 |
| 008 | Monza | Drive timed laps on the real circuit | 007 |
| 009 | Telemetry and lap analysis | Keep every lap, review its data and compare laps | 007 |
| 010 | Tyres, fuel and damage | Manage wear, weight and repairs while driving | 007 |
| 011 | Car setup | Change the car, then compare results before and after the change | 009, 010 |
| 012 | Bots | Race against a full grid with different skill levels | 008, 010 |
| 013 | Race weekend | Drive optional practice, qualifying and the race, with pit stops and penalties | 011, 012 |
| 014 | Race analysis | Review stints, pit stops, positions and pace after a race | 009, 013 |
| 015 | Season results | Earn points, follow the standings and get next season's budget | 005, 013 |
| 016 | Multiplayer | Share a race weekend with other players | 013 |

**Milestone after 002:** the first deployment, so that the project is online early and every later feature is published as it is finished. It gets its own short spec.

```mermaid
flowchart LR
  F001[001 Project setup] --> F002[002 Accounts]
  F001 --> F003[003 Game data]
  F002 --> F004[004 Admin]
  F003 --> F004
  F002 --> F005[005 Start a season]
  F003 --> F005
  F005 --> F006[006 Drivable car]
  F006 --> F007[007 Test circuit]
  F007 --> F008[008 Monza]
  F007 --> F009[009 Telemetry and lap analysis]
  F007 --> F010[010 Tyres, fuel, damage]
  F009 --> F011[011 Car setup]
  F010 --> F011
  F008 --> F012[012 Bots]
  F010 --> F012
  F011 --> F013[013 Race weekend]
  F012 --> F013
  F009 --> F014[014 Race analysis]
  F013 --> F014
  F005 --> F015[015 Season results]
  F013 --> F015
  F013 --> F016[016 Multiplayer]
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

Recording starts with feature 006. Each later feature adds its own values:

| Feature | Values added |
|---|---|
| 006 | Speed, throttle, brake, steering, gear, engine speed, position, forces, wheel speed and slip, suspension travel, wheel load, assists |
| 007 | Lap, sector, distance around the lap, track limits, surface under each wheel |
| 010 | Tyre type, temperature, pressure and wear for each wheel, brake temperature, fuel, energy use, damage by part |
| 011 | The exact setup used |
| 013 | Race position, gaps, pit stops, flags, penalties, weather and track temperature |

Rules for stored data:

- The player's car records all values 60 times per second. Other cars record a smaller set, 10 times per second.
- Every lap stores the car setup, simulation version and track version that produced it, so that comparisons are fair.
- Lap and stint summaries are stored in the database. The detailed data is stored as compressed files.
- Data is uploaded after each lap. If the connection fails, it is kept in the browser and sent later.
- Players can download their own data. Only the player can see it unless they choose to share it.

## Assumptions to confirm

Before 009:

- All detailed data is kept for the current season. From older seasons, the game keeps every summary but detailed data only for best laps and races.

Before 015:

- The calendar holds all 22 rounds of 2026. Monza is playable, and the others are shown as not yet available.
- The championship counts only playable rounds, so the first season has one race. An admin can add more Monza rounds.
- Budgets for the first season follow the real 2026 constructors' order, mapped to fictional teams.

## Later

- Facebook login, once Meta's requirements are clear
- Two-step login, at the latest before there is more than one admin
- A short demo drive without an account
- More tracks, one spec for each
- More seasons and languages
- Steering wheels and changing weather
- iOS and Android apps
