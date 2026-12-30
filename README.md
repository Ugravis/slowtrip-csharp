# slowtrip

[![CI](https://github.com/Ugravis/slowtrip-csharp/actions/workflows/ci.yml/badge.svg?branch=develop)](https://github.com/Ugravis/slowtrip-csharp/actions/workflows/ci.yml)

Game in C# — SDL3, SDL_GPU, Jolt. Target: stable 60 fps on desktop.

## Install

Download the file for your system from the [releases](https://github.com/Ugravis/slowtrip-csharp/releases).
The builds are not signed, so the first launch needs a confirmation:

- **Windows 11** (x64): run `slowtrip-…-setup.exe`; on the SmartScreen warning, *More info* > *Run anyway*. `…-portable.zip` runs without installing.
- **macOS 15+** (Apple silicon): open the `.dmg`, drag slowtrip to Applications and open it; dismiss the warning, then *System Settings* > *Privacy & Security* > *Open Anyway*.

Windows needs a graphics driver with Vulkan support. There is no Linux release yet: build from source.

## Build

Requires the .NET 10 SDK (see `global.json`).

```sh
dotnet build Slowtrip.slnx
dotnet test --solution Slowtrip.slnx
dotnet run --project src/Slowtrip.App
dotnet run --project src/Slowtrip.App -- --benchmark 10   # uncapped, prints frame stats
```

Each launch uses a random terrain seed (shown in the dev panel); pass `--seed <n>` to reproduce one.

Driving: the game starts in a vehicle (the heavy pickup, coil axle at the front, leaf axle at the rear), parked with the others
on the spawn, lightest on the left. WASD (ZQSD on AZERTY) or the arrows drive: forward/back are
throttle or brake depending on the direction of travel (automatic gearbox, reverse engaged at
standstill), left/right steer, Shift (held) drifts. I starts or stops the engine (either throttle starts it too), P toggles the parking brake, which also holds on every wheel on a slope
(throttle under it revs the engine, clutch open: release it to launch), Tab /
Shift+Tab switch to the next / previous vehicle, also on foot. The camera follows behind; drag to orbit, wheel to
zoom. V switches between this chase view and the driver's eyes (first person: look around the cab
with the mouse, the view rolls with the vehicle and swings back to the road while driving; looking back leans out of the
window on the left, over the shoulder on the right) and, for long vehicles (the 10x10), a third one centred on the last axle, left when changing vehicle or getting out. Getting in, out or into another vehicle always captures the mouse again. R puts the vehicle back on its wheels, dropped from 1.5 m: the driving keys shift it by up to about a metre as it falls. A vehicle that falls off the map comes back by itself (R does it at once), with its trailer and loads, where it last stood safely, else inside the nearest edge (`VehicleFleet.Rescue`); on foot, you stop at the edge. C gets out, at any speed: the vehicle freezes
(engine off, parking brake on).

A mannequin sits at the wheel of the driven vehicle, hands on a steering wheel that turns with the front wheels; the hands turn with it, one going back for a new grip while the other holds, and rest at nine and three o'clock with no steering key held. `driver`
in the vehicle's JSON places the seat, the floor, the pedals and the steering wheel (`lockAngle`: its turn from centre to lock); the eyes of the
first-person view follow from the seated body (`DriverDefinition`, `DriverPose`, `SteeringGrip`, `SteeringMotion`).

Winches: every vehicle but the compact SUV, the GT3, the two vans, the three tractors and the road train's truck has one at the front; the 6x6 truck, the fast bogie carrier and the harvester have a second one at
the rear. T frees the cursor and opens the winch panel; the anchors within reach light up (bollards, rocks,
stumps, trees, other vehicles' tow points). Click one to hook the cable, which starts loose and bends over the
ground and obstacles in its way; a click anywhere else captures the mouse again (Esc frees it). Y (held) reels
in, slower as the load grows, H (held) lets out, T unhooks. The bar shows how hard the winch and the vehicle
labour, the figure the pull on the cable: on two driven wheels the tires slip long before the winch reaches
its limit. With several winches, T unhooks and leaves the panel open, a second T closes it, and Shift+T
selects one, the other, then all the hooked ones together. The panel comes back with a vehicle whose cables
are out. A vehicle towed with nobody at the wheel, whichever of the two has the winch, steers after the cable
and brakes when it catches up, no harder than a calm driver: slam on the brakes and it hits you; release its
parking brake with the P light in the panel. It is put back on when the cable is unhooked. At the wheel of a
vehicle others are hooked to, an orange panel works their winches the same way: Y and H while the vehicle's
own panel is closed, T on a vehicle without a winch, and the buttons at any time. The Lab's "Winching"
station, left of the spawn, has a pit and slopes up to platforms with a different anchor each (or start with
`--winch`). F8 (or `--anchors`) colours every anchor near: green offered, amber left out next to a better one,
red out of reach, grey on the vehicle itself.

Tow bar: a rigid triangle between two vehicles, with U or from the quick menu, at the wheel or on foot. With 1 to 2.5 m between
the tow points of the two vehicles (`TowBarFit.MinLength`, `MaxLength`), roughly in line, moving or not, that of the vehicle to pull lights up, and hovering it shows the
bar. Click (on foot, aim with the crosshair) to fit it: tip on the nearest tow point of the vehicle that pulls, base through that of
the other (under the body of one without). Fitted askew, its arms slide as the vehicles roll until the triangle is even, then lock (`TowBar.Settle`).
Release the other's parking brake with Shift+P (on a winch cable too), the P light in the panel or, at the wheel, the quick menu, then drive, forwards or backwards: it follows like a trailer, steers its
front wheels the way it is taken and brakes along (`TowBar.Assist`). V has the rear view, from its far end. U, the quick menu or the panel takes the bar away: the
vehicle stays there, braked. Choosing a winch anchor gives up choosing the bar, and the other way round. Two massless rods in the solver
(`PhysicsWorld.CreateRod`), nothing while there is none. The arms are solid: they stop against the other vehicle and what stands around. `--vehicle pickup_ifs --tow-bar suv_compact` starts with one.

Fuel: the "Condition" panel at the bottom of the left column shows the litres left, a gauge and the consumption in litres per minute (mean of the last
3 s, renewed every second). An engine burns its
idle rate plus fuel in proportion to the power it delivers, so speed, slopes and soft ground count by themselves; it burns five
times faster than a real one (`FuelConsumption.Pace`). Once working, four-wheel drive adds 35 %, the diff locks 25 %,
low range 30 % and soft tires up to 20 % at the lowest pressure; they add up. Out of fuel, the engine stops and does not start
again. The fuel station stands 70 m to the right of the spawn, on the Lab map only (the World holds nothing but the spawn): within
its painted circle, hold E at the wheel to fill up, a popup shows the progress. An empty tank takes 15 s for a car and 20 s at most: large
tanks get a higher flow. Tanks hanging below the body collide. The dev panel sets the fuel of the active vehicle; a restart
fills every tank.

Damage: the same panel counts the damage points out of what the vehicle takes (`durability` in its JSON: 600 for the GT3, 1000 for
the heavy pickups, 1500 for the 6x6, 2000 for the 10x10...). A hit costs the same points to all of them, by the speed it takes away:
nothing up to 1.5 m/s, then with its square: about 60 points at 6 m/s, 170 at 9. One impact costs 300 points at most for a durability
of 1000, doubling for each 1000 more (424 for the 6x6, 600 for the 10x10). Hits of the body, the rims and the parts under it count, and suspensions
bottoming out: landing from about 4.5 m/s (a 1 m fall) for independent ones, 5.5 to 7 for beam axles. Only the static world hurts: other vehicles
and loose props cost nothing. Crawling over obstacles is free. No contact callback: whatever the physics step does to a
body's velocity beyond the forces applied is contacts (`Vehicle.Damage.cs`). From 80 % the engine loses 15 to 50 % of its power
and stalls, every 40 s then every 10 s on average: I starts it again. A hit never breaks the engine at once: it leaves one point (999 out of 1000), a last chance; the next one
breaks the engine, which does not start until repaired. Short messages under the station bar tell the points of the last impact, a stall, a broken engine or a repair;
their bottom edge shows the time they have left. The repair station, an open-air bay
between the fuel station and the lanes of the Lab, repairs everything at a press of E at the wheel; tow a broken vehicle there with another one. The dev panel sets
the damage of the active vehicle; R (recover) neither hurts nor repairs, a restart repairs every vehicle.

Cargo: every vehicle but the road tractors has a cargo box, drawn with yellow edges and filled up to the share of its volume in use. Its size gives the
volume it holds, `cargo` in its JSON the weight (150 L and 90 kg for the GT3, 4.1 m³ and 1.5 t for the heavy pickups, 8.7 m³ and 7 t for the 6x6, 21 m³ and 10 t for
the 10x10, 54 m³ and 14 t for the road train's truck). Whichever limit is reached first stops the loading. The "Cargo" panel, in the left column (scrolled to its end by default), shows both on one bar: the volume
fills it, the weight is the needle, each a share of its limit. The goods weigh on the vehicle for real: mass, centre of mass and
inertia of the body change with them (`Vehicle.Cargo.cs`), so it pulls away and brakes slower, and tips sooner.
A load leveler (`LevelSuspension`) stiffens the springs of each axle for the load it carries: it takes back 70 % of the squat, and the
body stays about level. Empty, the springs are those of the JSON. Air springs keep their height whatever the load. On the Lab map
only, a supply depot stands 100 m to the right of the spawn, past the fuel station, and a base camp at the end of a short road
with one bend. Stopped in the orange bay, E opens a panel with two tabs: the goods of the vehicle, to unload, and those of the site,
to load. In both, each row has a quantity and a button that moves so many at once. OK, E or Esc closes the panel, Cancel puts everything back first. The site tab also tells what
was delivered there since the game started. Each site has its own goods and
takes only some (`CargoSiteDefinition`: so many units of a good, or `Unlimited` as all are for now): the camp refuses spare parts, and has rock samples to bring back. Volume and weight of each kind
are in `CargoCatalog`. The dev panel fills the active vehicle to a given level; a restart empties the vehicles and restocks the sites.
With a trailer that carries goods attached, the panel first asks which of the two to load or unload: they are separate containers, and
Cancel restores both. `--cargo` starts at the depot, half loaded, with the panel open.

Springs (`SpringKind`, per axle in the JSON): coils; leaves, whose friction damps too; air bags, which hold the ride height whatever the
load (rate and pressure follow it) and stiffen as they are squeezed; rubber torsion, a tube with the wheels on trailing arms, stiffer as
it twists and its own damper for the most part. Air goes with solid axles or independent wheels, rubber with independent wheels only.

Rolling over: an anti-roll bar (`antiRoll`) holds the body up to the point where the axle lifts a wheel (`Suspension.BeamAntiRoll`), and stiffens with the
load like the springs. `rollAssist` takes a share of the overturning moment off, whole as long as half of the wheels are on the ground. Fully loaded, a road train
or a semi-trailer takes full lock at 70 km/h; banks, obstacles and more speed still turn it over.

Bicycles: a carbon road bike and a full-suspension mountain bike (`src/Slowtrip.App/Assets/Cycles`) wait in a third row, 15 m behind the
trailers, on their stands. They are entered and left like any vehicle, and come after them with Tab. Forward pedals, back brakes, then walks the bike
back; the gears (11 on the road bike, 7 on the other, on the HUD's cassette) shift by themselves to keep a cadence between 66 and 92 rpm. Shift (held)
sprints: the rider stands on the pedals, hands on the drops of the road bike, and the view widens as when running; off the pedals, steering with it slides
the tail. The down arrow lifts the front wheel and the up arrow the rear one (they drive other vehicles): let go in time, or go over; in a jump they turn the bike. Space hops (`hopHeight`: 14 cm on the road
bike, 42 cm on the other). To move off, the rider pushes once on the ground with the left foot, then pedals; off the pedals, one leg stays more bent than the other, the one inside the turn when leaning; to stop, they put their weight on the right pedal, land the left foot a little ahead, at the same pace however slowly the bike stops, then bring the right pedal back up (`Vehicle.Footing.cs`, `PedalDrive.Rest`). They walk the bike back with one foot then the other, turn their head into the turns, and on the mountain bike take the inside foot off its pedal in a slide. On a motorcycle the foot trails on the ground until it rolls, then goes up on its peg. They also stand to climb slowly, and lie on the extensions of the road bike above 32 km/h, or bend a little over the bar of the other as it gets faster (`RiderPosture`). A hard blow, a
slide or going over the bar throws them off: the player is then on foot, and the bike lies there until someone takes it. There is no engine,
fuel, damage, cargo, winch nor hitch. The tires are inflated and deflated from the "Tires" panel
or the quick menu, like those of the others, each kind within its own range (`PressureDefinition`, `tire.pressure` in the JSON): 3 to 8 bar on the road bike, 0.9 to 3 on the other. A bicycle is a `Vehicle` whose definition has a `cycle` (`CycleDefinition`: rider, power, gears,
frame): it shares the suspension, the tires and the cameras with the others, at two wheel casts a step; the balance and the falls, those of any
two-wheeler, are in `Vehicle.Balance.cs`, the rider in `Vehicle.Cycle.cs`, the legs in `PedalDrive`, the pose of the rider in `CyclePose`, the look in `CycleMesh`. Its blueprint has a film of its own (`CycleRide`, `CycleTrack`, `RibbonHologram`, `CycleFilm`): the wheels roll in alone, the rest finds its place on them, then banked turns, rollers, a loop, a trick over a jump and a wheelie on a ribbon of light.

Motorcycles, in the same row: a road superbike (300 km/h, leans 45°, turns at 1.4 g) and a motocross bike (140 km/h, 310 mm of travel). They are two-wheelers with a `cycle.motor`
(`MotorcycleDefinition`: stance, swingarm pivot, footpegs, bodywork) instead of `cycle.pedals` (`PedalDefinition`), and the powertrain, engine, fuel, ignition of
any other vehicle; hits do not damage them. Forward starts the engine, then rides; back brakes, then walks the bike back. Without insisting they give about 70 % of their torque; Shift (held) gives
the rest, for the fuel it burns: `boost` (`BoostDefinition`, `Vehicle.Boost.cs`) works on any vehicle with an engine, no other has one yet. The view widens with it and with the
speed (`BoostView`). The rider bends down with the speed, lies on the tank or stands on the pegs under boost, and goes to the inside of a turn, knee or leg out
(`RiderPosture`, `Vehicle.Motorcycle.cs`). Off boost, the rider eases the throttle in fast turns. Turning and sliding never throw them. Slowly, they turn about upright, within a few metres (`CorneringAtSpeed`). Traction control keeps the rear tire from spinning; the front wheel only lifts when asked to (down arrow). They do not hop.
On any two-wheeler, coming down about on the wheels (within 55° of upright) always holds, from any height (`AbsorbLanding`); only a high obstacle (a wall, a vehicle: over
rocks and logs they hold on, `HitSomethingHigh`), going over the bar or landing on its side throws the rider, whose eyes go down to the ground, then back up on foot, longer the harder the fall (`FallView`, `FallToast`). From high enough, the bike bounces once. Soft tires are shown flatter than they are
(`TireSquash`). Strapped on a trailer, they stand straight up, wherever they are across its floor (`HoldUpright`, `TieCycle`). Their own look is in `CycleMesh.Motor.cs`: upside-down fork, single shock on the swingarm.

Vehicles on tracks: six of them, without tools (no blade, boom nor bucket), with a tow point on every side and, on the three carriers, a winch at the front (the fast one has another at the rear), in their own parking row between the trailers and the two-wheelers.

| Vehicle | Transmission, steering | Road wheels | Belts |
|---|---|---|---|
| Light tracked transport, 15 t (after the Patria TRACKX) | automatic, double differential | independent, torsion bars | steel with rubber pads, sprocket at the front |
| Medium excavator, 17 t (after the Caterpillar 320E, cab on the left) | hydrostatic, counter-rotation | rollers, no suspension | steel |
| Tracked carrier, 13.5 t (a crawler dumper, after the Prinoth Panther T12) | hydrostatic, counter-rotation | independent, coil springs | rubber |
| Bogie tracked carrier, 9 t | hydrostatic, counter-rotation | pairs on rocking beams, coil springs | rubber |
| Bulldozer, 18 t | three gears, clutches and brakes | rollers on frames that rock against each other | steel, triangular, high sprocket |
| Fast bogie carrier, 11 t (after the CHETRA TM-140) | automatic, double differential | pairs on rocking beams, torsion bars | steel |

The driving keys are the same. At rest, left and right alone turn them on the spot, or the bulldozer about its braked track; backing up, they steer as a car does, and stopped, they steer as they last went, until they go forward or the engine stops. In low range the
hydrostatic ones go slower and push harder. Their definition has `tracks` (`TracksDefinition`), its `axles` being the road wheels, and `powertrain.hydrostatic` (`HydrostaticDefinition`) for those without a
gearbox. No link is simulated: each belt has one speed (`TrackDrive`), shared by contacts that meet the ground as wheels do, flatter, plus a few where the belt rises to its ends (`Vehicle.Tracks.cs`). What
resists a turn is the belts dragged sideways (`turnGrip`). Bending the belts burns fuel too (`friction`): most of what the slow ones use. They grip every ground alike, for now, and have no tire pressure. The belts are drawn round their wheels, wherever these are, and over the rocks they bear on, by `TrackPath` and `TrackMesh`. Their two ends look ahead for what is too steep to climb (`Vehicle.StopNoses`).
Off the pedals they slow down by themselves, about 2 m/s². What drives them shows too (`TrackDrivetrain`): shafts and a steering unit, or a pump, a hose to each side and a motor in each sprocket.

Turrets: any vehicle may have one (`turret` in its definition, `TurretDefinition`). `Turret` holds where it points and how it moves, and knows nothing of what carries it; `Vehicle.Turret.cs` stops it against obstacles and
moves its collision boxes, and its weight, once it comes to rest. Two modes. `View`, on the light tracked transport: it turns after the driver's view, with a lag, engine running; Q (A on an AZERTY keyboard) locks it. `Work`, with
`carriesBody`, on the excavator: the whole body turns on its undercarriage; Q goes to work mode and back; in it the steering keys turn the body instead of the tracks, and start the engine if need be. Where E has several actions to offer, Q first chooses between them.

Tipping beds: the tracked carrier (a ram along each side) and the bogie tracked carrier (one ram under the floor, between the two beams that hold it off the frame) raise theirs with the left mouse button, held, and lower it with the right one, while the
cursor is captured. The engine must run, and is not started by it; released, or the engine stopped, the bed stays where it is. Nothing is poured out yet: the goods go up with the bed. Any vehicle whose goods lie in a box may have one
(`tipper` in its definition, `TipperDefinition`: bed, beams under it, axis, highest angle, rams, tailgate). The parts know nothing of each other: `RamLinkage` turns the length of a ram between two anchors into an angle and back, `RamPose` places its
barrel and rod, `Tipper` runs the first ram at the flow of the pump and gives the angle, `Tailgate` hangs from its top hinges, plumb once it has swayed, latched while the bed is down. No physics body nor joint: `Vehicle.Tipper.cs` stops the bed
against obstacles, moves the centre of mass and the springs with it at each step, and sets its collision box once it comes to rest. The tailgate meets nothing but its stops.

Articulated vehicles: one for now, a wheel loader of 11 t (after the Cat 930G, without its arms nor bucket), parked with the vehicles on wheels. It is made of two frames on an upright hinge and steers by folding up to 40° either way:
left and right fold it while they are held, engine running; released, it straightens by itself as it rolls (`returnRate`); standing, or with the engine stopped, it stays folded as it is. The driveline panel tells by how much. Folded, its throttle fades before it goes fast enough to tip over, and at speed it folds less.
Four-wheel drive is on to start with (`driveline.fourWheelDriveOn`); it also has low range and differential locks. The front axle is bolted to its frame (`FixedAxle`), the rear one rocks 11° either way about a pin (`OscillatingAxle`): no springs, and all four wheels on the ground.
Any vehicle on wheels may have an `articulation` in its definition (`ArticulationDefinition`: hinge, highest angle, rate, weight and boxes of the frame without the cab, rams). The hinged frame is a second Jolt body on a motorized hinge (`PhysicsWorld.CreateHinge`):
its weight and boxes move with it, nothing is rebuilt. `Articulation` says how fast the hinge turns, `Vehicle.Articulation.cs` ties the bodies together. The two rams and the propshaft, whose double joint is on the axis of the hinge, are looks only. Its front tow point is on the hinged frame: cables and tow bars pull on that body (`Vehicle.BodyAt`). `--folded` starts with it folded.

Forestry machines: two, on eight wheels, articulated too, without their booms. The harvester (`harvester_8w`, 19 t, after the John Deere 1270G) has its engine on the rear frame and a winch at each end. The forwarder (`forwarder_8w`, 16.1 t, after the 1510G) has its engine ahead of the cab and one winch at the front; it takes 15 t of goods on its rear frame, which carries their weight.
Their cabs stand on a frame that does not turn (`chassis.undercarriage`): a plate on one fixed foot and two rams stays level (`turret.leveling`, `CabLeveling`), up to 17° of bank and 9° of slope on the harvester, 10° and 6° on the forwarder. The slewing ring is on that plate. The cab turns after where the driver looks, but starts locked (`turret.lockedAtFirst`): Q frees it.
Steering folds them up to 44°. Their frames also roll one from the other, up to 17° either way (`articulation.maxRoll`), freely until the vehicle is parked, when a brake holds it (`rollLock`). A third body, the joint, stands between the two: it steers on a motorized hinge, and the hinged frame rolls on it.
Each side of each frame stands on a bogie (`WheelBogie`): two wheels on a beam that rocks 15° either way and shares the load, no springs. A hydrostatic transmission (`Vehicle.Hydrostatic.cs`) with two ranges and differential locks drives all eight, or the rear bogie alone with all-wheel drive off: off the pedals it brakes by itself.
5, the quick menu or the driveline panel lay tracks over the bogies, or take them off, standing (`bogieTracks`, `BogieTracks`): the vehicle rises, then they all grow round the wheels in 3 s, from under the bogies up. They weigh 1.7 t a pair, grip better on earth, sand and snow, worse on asphalt, roll harder (more fuel) and hold the vehicle to 10 km/h. They raise the vehicle by their thickness, 7 cm.
Between its two wheels a track carries the vehicle on what stands there: one more wheel cast per beam, with tracks on only (`CarrySpan`). Its plates follow the tires and that ground (`BogieMesh`). In the Lab they are on from the start; `--tracks` starts with them being laid.

Trailers: ten of them (`src/Slowtrip.App/Assets/Trailers`) wait in their own parking row, 15 m behind the vehicles. Each goes on the hitches made for it
(`Couplings.Accepts`), which says nothing of the power to pull it:

| Trailer | Hitch | Fitted to |
|---|---|---|
| Compact, 0.9 t of goods | ball, or combined | compact SUV, panel van; combined on the independent pickup, the starting heavy pickup and the 4x4 camper van |
| Utility, 4.5 t | hook, or combined | the other heavy pickup, 6x6 truck, 10x10; same combined ones |
| Gooseneck camper, to live in, 0.3 t of goods | ball in the bed | the other heavy pickup, which keeps its hook |
| Central-axle, 13 t, 2.87 m high inside | any hook, underslung or not | road train's 6x4 truck; every vehicle with a hook |
| Curtain-sider semi, 24 t, 2.70 m high inside | standard fifth wheel | 4x2 road tractor; 4x2 low tractor |
| Mega semi, 24 t, 3.00 m high inside | low fifth wheel | 4x2 low tractor |
| Tanker semi, 24 t of fuel (`cargo.liquid`), 18 t on board at the start; no loading yet | high fifth wheel | 6x4 tractor; 4x2 road tractor |
| Car trailer, one car of 1.5 t | ball, or combined | as the compact one |
| Flatbed, 30 t of vehicles, for leaving the road | high fifth wheel | 6x4 tractor; 4x2 road tractor |
| Gooseneck low-loader, 40 t of vehicles | high fifth wheel | 6x4 tractor; 4x2 road tractor |

Three tractors, each for its use: the 4x2 road tractor (standard and high fifth wheel, differential lock, low range), the 6x4 all-round
one (high fifth wheel, front axle that can be driven, locks, low range, for leaving the road) and the 4x2 low one (low and standard fifth wheel, low-profile tires, no
option). The road train is a 6x4 truck (`rigid_6x4`: leaf-sprung solid front axle, two air-sprung solid axles behind that are no bogie) and its central-axle
trailer (`trailer_central_axle`: two air-sprung solid axles), 18.74 m in all, each with a curtain-sided body of 7.82 m, 0.75 m apart. The truck's hook is under its frame,
1.2 m ahead of its tail (`UnderslungHook`): the bodies never meet, however tight the turn. Only a drawbar low enough gets there (`LowDrawbar`, hung under the trailer's
rails at `drawbarRoot`): not the utility trailer's.
A fifth wheel that takes two heights rises for the higher one (`raisedHeight`). Behind the cab their frame is bare (`bareFrame`).
A fifth wheel waits 7 cm lower and rises to attach; a drawbar goes up or down by 0.2 m at most to meet the hitch (`DrawbarPlay`), so that the trailer rides level.
The gooseneck camper (`trailer_gooseneck_camper`) goes on a ball in the pickup's bed (`HitchKind.Gooseneck`), just ahead of the rear axle. The bed holds either goods or the trailer
(`Vehicle.TakesGoods`, `Vehicle.BedTaken`): loaded, it cannot attach it, and says so (`VehicleFleet.TrailerBlocked`); attached, it takes no goods. The trailer's post waits over the tailgate and comes down on the ball (`Vehicle.PostFoot`).
A trailer the vehicle has backed up to but has no hitch for says which one it needs, over its coupler and in the "Trailer" panel.

Reverse until the hitch is within 0.6 m of the coupler and stop: E on the prompt, G, the "Trailer" panel (last of the left column) or the quick menu
attach it. The same but E detach it, at a stop: its legs go down, then it is let go. Attached, its tires follow the pressure set for the vehicle. So does its handbrake: releasing it
from the winch panel releases the vehicle that tows it, and the two come along the cable together. The two bodies are joined by a Jolt constraint at the hitch
(`PhysicsJoint`), with the freedom of each kind of coupling (`Couplings.Freedom`): a semi-trailer rests part of its weight on the tractor, ahead of its
rear axle, and hardly leans on its own. The trailer brakes and lights its tail lamps with the vehicle; R and the stations move both, still
attached. When E could do several things, the first by priority is offered (`VehicleAction`), and Q picks the next one.
`--trailer <id>` starts with one attached, `--vehicle <id>` in a given vehicle.

Trailers that carry vehicles (`trailer.deck` in the JSON: `trailer_car`, `semi_flatbed`, `semi_lowbed`): attach the trailer, stop, lower its ramps (K),
change vehicle and drive up, or pull a wreck aboard with the trailer's winch; then strap everything on the floor (J) and fold the ramps, even while driving. Both keys
work at the wheel of what tows the trailer (also in the "Trailer" panel and the quick menu) or stands on it, and on foot beside it. Vehicles go up with their own
trailer, several at a time. A vehicle with an axle in the air at the top of the ramps needs its diff locks. Each ramp finds the ground under it (`RampGround`), whatever the slope, and
swings about its hinge (`RampMotion`), and stops against a load that sticks out past the floor as it folds (`LimitRamps`): it bounces behind a trailer that drives off with its ramps down. Stands hold the tail meanwhile, and raise it if it had sunk.
The ramps up to the neck of the low-loader fold on it, which frees its whole floor: a small button of the panel, or the quick menu.
The two semi-trailers have a winch, which the vehicle that tows them works like its own (T). The panel lists the vehicles strapped and their weight; more than
`maxWeight` shows in red, nothing else: the consequences are the driver's. A mark on its bar shows the load above which the convoy is exceptional (`Vehicle.ConvoyMargin`).

Wheels feel the static world only, for speed. The floor and the ramps are `Platform`s: boxes in a layer of their own, which only the casts of
vehicles near such a trailer look at (`GroundScope`), and which push back on the trailer what the wheels put on them. A strapped vehicle (`Vehicle.Strapping.cs`) is
taken out of the physics: it is moved with the trailer, whose body takes its mass, balance, inertia and collision boxes. It costs nothing but its pose.
The springs of the trailer and of its tractor follow the load as it drives on (`LevelForRide`), so strapping it moves nothing. What is parked on or against such a
trailer goes to sleep with it as one (`RestTogether`): they would nudge each other for ever.
`--load <id>,<id>` starts with vehicles strapped on the trailer given, `--ramps` with its ramps coming down. `--tipped` starts with the bed of a dumper raised.

Ignition: the starter turns for 0.6 s (GT3) to 2 s (10x10), from the vehicle's mass (`Vehicle.Ignition.cs`), while the engine and the
edge of a toast crackle in green, faster towards the end. A broken engine crackles in red and gets stuck part of the way, for as long as I is held; so does an empty tank, in amber. The exhaust then
smokes (`ExhaustSmoke.cs`): a burst as the engine catches, more with revs and load, darker when worn or with `soot` in the vehicle's
JSON (diesels). `--engine` starts with the ignition on.

Engine and drivetrain: every vehicle shows its engine (green running, red broken), gearbox, transfer case, shafts, radiator and fan,
battery and exhaust. Looks only: they neither collide nor change how it drives. `engine` in the vehicle's JSON places the engine; the
gearbox, transfer case and propshafts follow from its layout (`Longitudinal`, `Transverse`, `Mid`) and the axles
(`DrivetrainLayout`). Shafts turn with their wheels, times the final drive; the axles left out in two-wheel drive are grey and
still, a locked differential is red. Above some 30 km/h the stripes of the propshafts blur into one colour: they would seem to turn backwards.

Blueprints: B in game (which holds still meanwhile), the entry of the start and pause menus, the Quick actions panel or the icon at the bottom
right of the vehicle HUD show every vehicle as a hologram, on the one driven when opened from a game. Each opening starts afresh. The list on the
left has a search box, the filters used most, and two buttons: every filter (`BlueprintTraits`: any of those picked in a group, in every group) and
the sort; a red bin clears them all. The button on a vehicle's row puts it beside the current one to compare them; a click
anywhere else on a row shows that vehicle alone.
The hologram turns when the page opens; once stopped, by its box or a drag, it stays so until put back or the page closes. Drag to turn, wheel to zoom, up and down for another vehicle, space for the rotation, F for full screen (without the
side panels, at the same scale); B or Esc closes. The bar gives plans from the side, the front and above, the dimensions, an exploded view, the
lamps lit, and the drivetrain running, with the engine's power flowing to the driven wheels, in two- or four-wheel drive. The vehicle driven shows its current
state: damage, fuel, goods, driveline; its tanks and cargo area are as bright as they are full, a broken engine and locked differentials are red.
The palette button, beside the full screen, picks the theme (`HologramTheme`), kept until the game is closed: Hologram, or Clean, which has plain lines only, without glow or scan lines, faint where
another part hides them. In Clean, the part pointed at comes before the others.
In the side, front and top views, the dimensions come with graph paper (`GridHologram`): squares of 10 cm, stronger lines every 50 cm and every metre, metres counted from the edges of the vehicle.
Animation (`BlueprintFilm`) drives the hologram round a track (`BlueprintRide`, `RideTrack`): real springs, two laps, a jump in slow
motion and, for a vehicle with a front winch, a hill it winches itself up. The cuts follow the place on the track, not the clock. Its time bar goes
to any moment, space pauses it, left and right skip 3 s.
The steering wheel and the front wheels turn over the moguls, seen over the driver's shoulder on the second lap; the exhausts smoke once the engine is
in place (`RideSmoke`: worked out once with the ride, one draw call, no upload).
The legend unfolds each layer into its parts: the eye hides, a click on the name isolates, and a slider leaves a ghost of what is hidden; it can
also name the parts on the drawing. The centre of mass is a part like the others. Pointing at a part names it; a click isolates it; the bodywork counts as one. The parts are those of the game
(`VehicleBlueprint`), so a new vehicle's JSON is enough to get its blueprint. `--blueprints` starts there; `--film 12.5` holds the animation at that moment, of the trailer
given by `--trailer` alone, or of it behind the one given by `--vehicle`.
Trailers follow the vehicles in the list. "Attach", on the sheet, hitches the one shown to any vehicle or trailer that goes with it (`BlueprintRig`, same rules as in game: `Couplings.Accepts`);
opened from a game, the blueprints show the trailer in tow. "Unfold systems" opens the doors, outside and inside, puts ramps and stands down, folds those of the neck and raises a lifted
fifth wheel (`BlueprintMotion`); the floor grows towards the ramps (`FloorHologram`), and the box fades out when there is nothing to unfold. Shown running, the exhausts smoke
(`RideSmoke.PlaceStanding`) and a trailer lifts its legs. An articulated vehicle unfolds only to 65 % of the most it folds, and the optional
tracks of wheel bogies are always shown on their wheels (the legend hides them).
With a trailer, the animation starts as the vehicle backs up to it; one that carries vehicles then gets the heaviest that fits (`RideLoad`), up its ramps and strapped. A trailer shown alone gets a
vehicle to tow it: that one and the load are pale outlines, only there for it. The track is gentler and has no hill (`RideTrailer`: the trailer turns about the hitch, as far as the coupling lets it).
Whichever stars, the vehicle or its trailer, jumps in slow motion and comes apart when it is its own turn in the air. The camera follows heights without the bumps (`BlueprintRide.Rise`).
On the last lap the doors of a room open and the camera goes through it; rear axles that steer show it.

Vans: `van_cargo`, a panel van with four independent wheels and no option, its hold loaded like any other; and `van_camper_4x4`, the same one raised, 4x4 (solid axles, on coils in front, on leaves
behind) and fitted out to live in. On foot, E opens and closes its side and rear doors; one walks straight in by the side (the rear is its hold, under the bed). Inside, E works what you
face: shower door and water, tap, hob, ceiling light, and the driver's seat, which takes the wheel. At the wheel, Shift+C goes to the back. The outer doors move like the ramps of a car trailer
(`SwingMotion`, shared with `RampMotion`): they stop and bounce on obstacles; the rear ones give way to what comes against them, fold back as far as half a turn, shake with the van's jolts, and come back; the sliding one, open, is part of the
van for the physics (`VehicleInterior.SolidLeaves`). They close by themselves as the van drives off, never on somebody. The shower door swings through whoever
is in its way, then eases them aside. The gooseneck camper has such a room too, with a side door
that swings outwards (`DoorKind.HingedSide`) and a double bed in its raised front (`AlcoveDefinition`): E climbs into it, crouched all the while (`Pedestrian.KeepLow`); walk off it to get down. Its goods go under the rear bench. Its bathroom is a long shower with a toilet and a basin in it. `interior` in the JSON gives any plain-bodied vehicle or trailer such a room: floor, walls, `doors`, `windows` and `furniture` (`InteriorDefinition`). For the physics the rest of the body
stays one solid shape, drawn as one volume (`VanOutline`); only people on foot meet its walls, furniture and goods (`Vehicle.WalkColliders`, shown by F7). In the blueprints, the furniture is the last layer of the legend, which unfolds by sort.
`--inside` starts in the van given by `--vehicle`, or the trailer given by `--trailer`, all open and on.

Rotating beacons (`lights.beacon`, `BeaconDefinition`): the 6x4 tractor, the wheel loader, the forestry machines, the bulldozer, the excavator and the two tipping crawlers. The quick menu switches them
(`Vehicle.ToggleBeacon`); they turn with the engine running only (`BeaconLit`). `trigger` says what switches one by itself: `Always` (on from the start), `WorkMode` (the excavator's), or `ExceptionalConvoy` (the tractor's),
over the French and European weight limits (`RoadLimits`: 19, 26 and 32 t alone on 2, 3 and 4 axles, 38 t with a trailer, 44 t on 5 axles or more). They cast no light: a plate spins and flashes in the dome (`BeaconMesh`), still when off. `paired` fits two, mirrored: the tractor's, at the front of its roof.

The quick menu (X held) offers everything a prompt does: doors and fittings, refuelling (which then goes on by itself until full), repairs, goods.

On foot (first person, 1.80 m like the mannequin): WASD walk, Shift runs, C (held) crouches, Space
jumps (held, it keeps jumping). Vehicles block you with their collision shape (lower body and cab, the
same boxes as their physics), tilt included; you can stand on the roof, the hood or the bed.
The bar at the bottom (`Hotbar`), on foot and with the fly camera, holds what they have at hand, on the top-row digits: 1 flashlight (or L),
2 tow bar (U too, but near a fitted bar U takes that one away and 2 takes another in hand). One at a time: taking one puts the other away. It shows in the right hand (`HeldItemRenderer`), the tow bar until it is
fitted. The flashlight is one spot of `SceneLights` without shadows, centred on the crosshair, nothing while off, lit once raised. On foot, items come up in hand and go back down (`HeldItemMotion`). `--hold flashlight` or
`--hold towbar` starts with it in hand, `--fly` with the fly camera.
The view sways slightly with the steps, dips on landing and widens by up to 4° running (`FootCameraMotion`), items in hand with it; *Settings* > *Camera motion* goes from 0 to 100 %, until the game is closed. Interactions aim with the steady camera.
Released keys leave a short glide (about 0.6 m from a run, 0.25 m from a walk). Facing a vehicle within reach, a "E - Drive" prompt shows on it: E takes its wheel. The
vehicle looked at wins, never one behind you. Esc frees the cursor here too, a click captures it.

F switches from the player (driving or on foot) to the fly camera. F again drops you on foot right
under the fly camera (you fall to the ground); Shift+F or Cmd+F (Ctrl+F) instead takes you back where
you were, at the wheel or on foot. The Player button of the Quick actions panel does the same.

Fly camera: the mouse is captured and moving it looks around. Esc frees the cursor;
while free, left-drag looks around (the cursor stays put) and a plain left click (outside the UI)
captures it again. Cmd (macOS) / Ctrl with + / - / 0 zooms the UI in, out, or back to 100%.
WASD moves horizontally, Space up, C down, Shift to boost, mouse wheel for speed,
One map is loaded at a time: changing map unloads the one shown with its vehicles, and the other starts over at its spawn, behind a loading screen.

F1 to cycle the performance overlay (compact FPS and frame-time graph by default, full, hidden), F2 the dev panel (terrain seed, biome parameters, regenerate, view), F4 to cycle terrain views (normal, biomes, altitude, slope), F5 to toggle contour lines, F3 to toggle chunk borders and info (or start with `--chunks`), F7 to cycle colliders, then colliders with terrain, then nothing (or start with `--colliders`): every collider but the heightmap (vehicle bodies, wheel stand-ins and suspension rays, cones, course obstacles, the pedestrian's cylinder on foot), then the heightmap collision mesh of the camera's chunk. The dev panel holds both toggles, the vehicles' centre of mass (on by default, a flat disc in the mannequin's colour, never hidden by the vehicle), the sun and ambient light, and the UI zoom. The game holds still, without a menu, while its window has no focus, and carries on when it gets it back. F6 (or Camera mode in the Quick actions panel, top right) switches to and from the Map camera: Map shows the whole map from above without fog; drag orbits, shift + drag or right drag pans, wheel zooms. Map (Quick actions panel, or start with `--map world|lab`) switches between Lab (the default: flat grey floor with a 1 m grid, red X and blue Z axes through the centre) and World (procedural relief). Both share the flat spawn at the map centre, outlined in white, sized to hold the parking row (one white-lined slot per vehicle, all sized for the largest) with a 1.80 m reference mannequin ahead of it, near the front (+Z) edge. Maps are independent: each keeps its terrain, props and camera poses while the other is shown (frozen, not simulated); a map is generated on its first visit.
Close the window (Cmd+Q / Alt+F4) to quit.

### Shaders

Shaders are written in HLSL (`src/Slowtrip.Render/Shaders`) and compiled to SPIR-V and MSL.
Compiled outputs are committed, so a normal build needs no shader toolchain. After editing a shader:

```sh
brew install glslang spirv-cross   # once
./scripts/compile-shaders.sh
```

### Icon

The source is `src/Slowtrip.App/Assets/Icon/slowtrip.svg`. After editing it, run `./scripts/build-icons.sh` (macOS)
and commit the outputs.

### Release builds

Daily builds run on the JIT. NativeAOT is only used for releases:

```sh
dotnet publish src/Slowtrip.App -c Release -r <rid>   # win-x64, osx-arm64
```

## Layout

| Path | Role |
|---|---|
| `src/Slowtrip.Sim` | Simulation. No reference to rendering, SDL or UI. Testable headless. |
| `src/Slowtrip.Physics` | Jolt rigid-body physics (JoltPhysicsSharp): world, bodies, ray casts, terrain collider. No SDL, rendering or UI. |
| `src/Slowtrip.Vehicles` | Vehicle simulation: JSON definitions (`src/Slowtrip.App/Assets/Vehicles`, `Cycles`, `Trailers`), suspensions, tires, powertrain, fuel, cargo, damage, towing, parking. Testable headless. |
| `src/Slowtrip.Gameplay` | Player-scale gameplay: walking character (terrain, obstacle boxes), interaction targeting. Pure math, testable headless. |
| `src/Slowtrip.Render` | SDL_GPU rendering (terrain, props, dev vehicles, Dear ImGui). Reads sim state, never writes it. |
| `src/Slowtrip.App` | Entry point, window, main loop, input, debug overlay. |
| `tests/` | Unit tests (xUnit v3). |

## Workflow

Gitflow + Conventional Commits.

- `feature/*`, `fix/*` → PR into `develop`
- `release/x.y.z`, `hotfix/*` → PR into `main`, then back into `develop`
- Tag `vX.Y.Z` on `main` → NativeAOT release (Windows, macOS)

CI: Linux on every PR. macOS and Windows on `main` only.

## License

[MIT](LICENSE)
