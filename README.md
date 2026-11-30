# Dead Drop

Dead Drop is a co-op horror delivery game for up to 4 players. Your crew lives out of an old van, takes delivery jobs from the van's computer, and drives packages to houses late at night. The roads are dark, fuel is limited, and the job is never as simple as it looks.

I'm building it as a senior student in Unity 6 (URP) with Netcode for GameObjects. Everything here is a work in progress, and the systems below are the ones that already work in the game.

![Main menu](Media/Screenshots/main-menu.png)

## Screenshots

| | |
|---|---|
| ![Save slots](Media/Screenshots/save-slots.png) | ![Invite page](Media/Screenshots/invite-page.png) |
| Up to 3 save slots, each with its own day, money and play time | The invite page: share the code and your crew shows up next to the van |
| ![The van at night](Media/Screenshots/van-at-night.png) | ![Inside the van](Media/Screenshots/van-room.png) |
| The van at night, with working headlights and interior lights | The controller's room with the computer, radar and bench |
| ![Deliveries on the computer](Media/Screenshots/computer-deliveries.png) | ![Shop on the computer](Media/Screenshots/computer-shop.png) |
| Picking a delivery on the van's computer | The shop tab |
| ![Driver seat](Media/Screenshots/driver-seat.png) | ![Cargo shelves](Media/Screenshots/cargo-shelves.png) |
| The driver's view: gauges, gear and speed readouts, engine and gearbox health | Packages and spare parts stored on the cargo racks |

## What works right now

### Online co-op
- Up to 4 players. The host creates a game from a save slot and gets a short join code. Friends type the code in JOIN.
- Everything connects through Unity Relay, so nobody has to port forward or share an IP address.
- Before the game starts, everyone waits on the invite page and is shown standing next to the van. The host presses START to take the whole group into the game, and friends can still join after it has started.
- The host is authoritative for everything important (the van, money, missions, items).

### The van
- Physics based driving with a manual gearbox (R, N, 1 to 5) and a clutch. You shift by grabbing the gear stick with the mouse and moving it through the H pattern.
- Fuel that burns as you drive, an engine health and a gearbox health. Grinding gears, over revving and crashing all wear things down, and a dashboard screen shows both as color coded arcs.
- Spare engine and gearbox crates. Open the hood, remove the broken part, unpack the crate and fit the new part where its white outline shows.
- If the tank runs dry with no fuel can nearby, a 60 second countdown starts. Find a can in time or the van explodes and the run ends.
- Players can walk around inside the van while it drives, and they ride along with it instead of falling out of the back.

### Roles and seats
- Four seats: driver, passenger, controller and delivery guy.
- The controller sits at the computer and uses an on screen cursor to pick deliveries, print the map and shop for gear (axe, shovel, flashlight, gun and food). The team can only ever own one gun.
- Deliveries have a pay, a distance, a difficulty and a timer. Running out of time or abandoning a delivery costs money.

### Packages and storage
- Small, medium and large packages that you carry one at a time and drop wherever you are looking.
- Shelves snap packages onto a grid. You can rotate them and stack them, so how you load the van decides how much you can carry. A ghost preview turns red when something will not fit.
- Packages take damage from hard drops and crashes.

### Saves
- Up to 3 save slots that can be renamed and deleted. A separate file stores each player's costumes.
- Save files are encrypted and signed, so editing one by hand makes the game reject it.
- Progress saves between deliveries, never halfway through one.

### Look and feel
- A late night look: moonlight, fog, bloom, color grading and lights on the van.
- Exhaust smoke, wheel dust, a slight camera shake and a wider view at speed.

## Controls

| On foot | |
|---|---|
| Move | W A S D |
| Sprint / Crouch / Jump | Shift / Ctrl / Space |
| Interact | E |
| Drop / Rotate item | G / R |
| Zoom | Right mouse |
| Pause menu (shows the join code) | Esc |

| Driving | |
|---|---|
| Gas / Brake | W / S |
| Steer | A / D |
| Clutch | Left Shift |
| Handbrake | Space |
| Start engine | Q |
| Shift gears | Hold left mouse on the gear stick and move it |

Movement keys can be changed in Settings.

## Built with
- Unity 6 (6000.3) with the Universal Render Pipeline
- Netcode for GameObjects and Unity Transport
- Unity Multiplayer Services (Relay) for online play
- The Input System and TextMesh Pro
- Blender for the van and character models

## Opening the project
1. Install [Git LFS](https://git-lfs.com) before cloning. Models and textures are stored with LFS.
2. Clone the repository and open the folder with Unity 6000.3.
3. Open `Assets/Scenes/MainMenu.unity` and press Play.
4. Online play needs a Unity Cloud project. To host your own games, link the project to your own Unity account in Project Settings > Services and turn on Relay.

## Project layout

| Folder | What's in it |
|---|---|
| `Assets/Scripts/Network` | Lobby, Relay, joining and the game session |
| `Assets/Scripts/Van` | Driving, gearbox, fuel, seats, the computer and the van's parts |
| `Assets/Scripts/Items` | Carrying, shelves, packages, fuel cans and spare parts |
| `Assets/Scripts/Player` | Movement, looking around, seats and riding in the van |
| `Assets/Scripts/Game` | Money, deliveries and the shop |
| `Assets/Scripts/Save` | Save slots and costume saves |
| `Assets/Scripts/UI` | Menus, loading screen and HUD |
| `Blender` | Source files for the models |

## What's next
- Houses to deliver to, with a platform where packages are dropped off
- A factory to load packages and finish each day
- Monsters, including mimics that take a player's place and houses that are not what they seem
- Costumes and the costume shop
- Bigger handmade maps, sound and voice chat
- Releasing on Steam

## License
There is no license yet, so all rights are reserved.
