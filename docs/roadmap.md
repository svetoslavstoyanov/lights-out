# Lights Out Roadmap

The first release contains the complete game with one real track, Monza. More tracks and seasons are added later as data and assets, without changing the game's rules.

The order is: project setup, accounts, admin and game data, then driving, then racing.

## First release

Each row is one Spec Kit feature with its own spec, plan, tasks and pull request.

| # | Feature | What becomes possible | Depends on |
|---|---|---|---|
| 001 | Project setup | Start, test and check the whole project from an empty repository | - |
| 002 | Accounts | Sign up, log in and reset a password by email; the web app also gets security headers | 001 |
| 003 | Profile and account deletion | Change display name and password, and delete the account | 002 |
| 004 | Admin | Create the first admin, give and remove the ADMIN role, and manage users | 002 |
| 005 | Game data | Browse teams, drivers, the 2026 calendar and circuits; admins can edit them | 004 |
| 006 | Start a season | Choose a driver, join that driver's team and see its budget | 002, 005 |
| 007 | Drivable car | Drive the chosen team's car on flat ground, with every value recorded | 006 |
| 008 | Test circuit | Drive timed laps with sector times on a short made-up track | 007 |
| 009 | Monza | Drive timed laps on the real circuit | 008 |
| 010 | Telemetry and lap analysis | Keep every lap, review its data and compare laps | 008 |
| 011 | Tyres, fuel and damage | Manage wear, weight and repairs while driving | 008 |
| 012 | Car setup | Change the car, then compare results before and after the change | 010, 011 |
| 013 | Bots | Race against a full grid with different skill levels | 009, 011 |
| 014 | Race weekend | Drive optional practice, qualifying and the race, with pit stops and penalties | 012, 013 |
| 015 | Race analysis | Review stints, pit stops, positions and pace after a race | 010, 014 |
| 016 | Season results | Earn points, follow the standings and get next season's budget | 006, 014 |
| 017 | Multiplayer | Share a race weekend with other players | 014 |

The first drafts of the stories for 003 and of the roles in 004 are in `specs/002-accounts/spec.md` at commit `92942a2`.

**Milestone after 003:** the first deployment, so that the project is online early and every later feature is published as it is finished. It gets its own short spec.

```mermaid
flowchart LR
  F001[001 Project setup] --> F002[002 Accounts]
  F002 --> F003[003 Profile and account deletion]
  F002 --> F004[004 Admin]
  F004 --> F005[005 Game data]
  F002 --> F006[006 Start a season]
  F005 --> F006
  F006 --> F007[007 Drivable car]
  F007 --> F008[008 Test circuit]
  F008 --> F009[009 Monza]
  F008 --> F010[010 Telemetry and lap analysis]
  F008 --> F011[011 Tyres, fuel, damage]
  F010 --> F012[012 Car setup]
  F011 --> F012
  F009 --> F013[013 Bots]
  F011 --> F013
  F012 --> F014[014 Race weekend]
  F013 --> F014
  F010 --> F015[015 Race analysis]
  F014 --> F015
  F006 --> F016[016 Season results]
  F014 --> F016
  F014 --> F017[017 Multiplayer]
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

Recording starts with feature 007. Each later feature adds its own values:

| Feature | Values added |
|---|---|
| 007 | Speed, throttle, brake, steering, gear, engine speed, position, forces, wheel speed and slip, suspension travel, wheel load, assists |
| 008 | Lap, sector, distance around the lap, track limits, surface under each wheel |
| 011 | Tyre type, temperature, pressure and wear for each wheel, brake temperature, fuel, energy use, damage by part |
| 012 | The exact setup used |
| 014 | Race position, gaps, pit stops, flags, penalties, weather and track temperature |

Rules for stored data:

- The player's car records all values 60 times per second. Other cars record a smaller set, 10 times per second.
- Every lap stores the car setup, simulation version and track version that produced it, so that comparisons are fair.
- Lap and stint summaries are stored in the database. The detailed data is stored as compressed files.
- Data is uploaded after each lap. If the connection fails, it is kept in the browser and sent later.
- Players can download their own data. Only the player can see it unless they choose to share it.

## Assumptions to confirm

Before 010:

- All detailed data is kept for the current season. From older seasons, the game keeps every summary but detailed data only for best laps and races.

Before 016:

- The calendar holds all 22 rounds of 2026. Monza is playable, and the others are shown as not yet available.
- The championship counts only playable rounds, so the first season has one race. An admin can add more Monza rounds.
- Budgets for the first season follow the real 2026 constructors' order, mapped to fictional teams.

## Later

- Google login
- Facebook login, once Meta's requirements are clear
- Two-step login, at the latest before there is more than one admin
- A short demo drive without an account
- More tracks, one spec for each
- More seasons and languages
- A language choice in the profile, together with the second language
- Steering wheels and changing weather
- iOS and Android apps
