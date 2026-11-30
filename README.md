# Dead Drop

Dead Drop is a co-op horror delivery game for up to 4 players. Your crew lives out of an old van, takes delivery jobs from the van's computer, and drives packages to houses late at night.

![Main menu](Media/Screenshots/main-menu.png)

## Screenshots

| | |
|---|---|
| ![Save slots](Media/Screenshots/save-slots.png) | ![Invite page](Media/Screenshots/invite-page.png) |
| Up to 3 save slots.|
| ![The van at night](Media/Screenshots/van-at-night.png) | ![Inside the van](Media/Screenshots/van-room.png) |
| The van at night. |
| ![Deliveries on the computer](Media/Screenshots/computer-deliveries.png) | ![Shop on the computer](Media/Screenshots/computer-shop.png) |
| Picking a delivery on the van's computer | The shop tab |
| ![Driver seat](Media/Screenshots/driver-seat.png) | ![Cargo shelves](Media/Screenshots/cargo-shelves.png) |
| The driver's view. | Packages and spare parts stored on the cargo racks |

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
- Shelves snap packages onto a grid. You can rotate them and stack them, so how you load the van decides how much you can carry.
- Packages take damage from hard drops and crashes.

## What's next
- Houses to deliver to, with a platform where packages are dropped off
- A factory to load packages and finish each day
- Monsters, including mimics that take a player's place and houses that are not what they seem
- Costumes and the costume shop
- Bigger handmade maps, sound and voice chat
- Releasing on Steam
