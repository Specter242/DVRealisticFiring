# Firing guide

How to fire well with Realistic Firing: steady steam, a clean stack, and the
least coal or oil. For what each control does, see the README.

## The habits that matter most

- **Fire ahead of the work.** Fresh coal takes about half a minute to catch,
  and an oil fire answers in a second or two. Build the fire up before a
  grade or a heavy start, and ease off before you shut off.
- **Fire light and often.** A few shovelfuls at a time burn clean. A heavy
  round smokes, chills the fire while it warms, and banks up.
- **Keep the door shut.** Crack it briefly after firing to burn off the
  smoke, then close it. Cold air through the door wastes more heat than air
  through the grate.
- **Read before you act.** The tablet and optional F6 overlay show the fire,
  the draft (choked when
  overstoked, thin when underfed, the smoke's color under it), the glass,
  and the boiler on dials, each grate zone's coal, and the next thing to do.
  The stack and the bed tell you the rest.
- **Keep the water in the middle of the glass.** Feed steadily, not in
  floods, and never let it get low.

## The tablet and automatic fireman

Carry the firing tablet or fit it to a large gadget mount in the cab. Steam
starting equipment that includes a shovel includes a tablet too; buy one
beside the clinometer or use **General → Equipment → Give firing tablet**
in the mod's settings (F8). Each tablet saves its selected page. On desktop,
use mouse mode to press the tabs and buttons while holding it. With the
Comms Tablet mod installed, these pages are its Firing app instead, and no
firing tablet is given.

The **Fire**, **Water**, and **Engine** pages show the readings and advice
also available through F6. A mounted tablet reads its engine; a held tablet
reads the engine you are tending. Between two locomotives, the readings
prefer the engine you were last in.

Open **Fireman** to give the automatic fireman orders:

- **Off:** you do the firing and feeding.
- **Keep It Alive:** a thin fire and about half pressure for a long stand.
- **Shunting:** pressure ready for stop-start work, clear of the safety valve.
- **Road:** pressure just under the safety valve for road work.

Before a pull, press **Heavy Work Ahead** to build the fire and fill the
boiler. Before shutting off or stopping, press **Easing Off** to let the
fire burn down and fill the boiler. Press an active call again to cancel
it. In multiplayer everyone else aboard is told of the call, so use it for
a player who is firing too, with the fireman off. The page shows his status and warnings; F7 still opens the separate
fireman controls.

You can take over a control he is working: move it and it is yours for a
minute. A new order hands the controls back. He handles stoker feed, jets,
jams, and retained table coal, but you still light the fire, break clinker,
and empty the ashpan. Check which engine the tablet is reading before
giving an order.

Open **Check** for the step-by-step checklists: cold starts on coal and
oil, injectors and water, cleaning the fire, the stoker, and drifting and
layover. They tick off as you work. The same checklists come on paper in
the **Firing checklists** booklet, one a page. Steam starting equipment
includes one once; buy another beside the clinometer or use **General →
Equipment → Give firing checklists** (F8).

After a run, press **Firing Report** on the same page. It shows the fuel and
water you used, how your fuel stood against par, the steam lost at the safety
valves, the heavy smoke, the lowest water in the glass, and what is left for
the next crew, with one tip for the next run. Compare the figures per kilometer
between runs.

Open **Fleet** to look after an engine while you are away. Use **Prev**
and **Next** to find its number. You can give orders from anywhere. In
multiplayer the host gives them. **Upgrades** on this page shows the
engine's fittings. Press **Watch** to return.

## Hand firing coal

**Shape the fire to the draft.** Fill holes first. A bare patch takes
about three times its share of air and chills the fire. On an S282 with a
brick arch, the back row draws hardest, especially the corners. Keep it
fuller to spread the air forward. Coal also creeps down a sloping grate
at speed. Without the arch the front draws hardest. The S060's shorter
arch changes the draft less. See [Each engine](#each-engine) and
[Upgrades](#upgrades-and-how-they-change-the-firing).

**Aim each shovelful** where F6 shows the coal running short. The grate
has nine coal zones. With the mouse, the **Keypad** in the open door gives
you six or nine targets. Face the fire to read left and right. The front
is the far end of the grate, even on the cab-forward. Check your target
under the crosshair.

| Aim in the door | Six targets | Nine targets |
| --- | --- | --- |
| High, farthest from you | Front left · Front right | Front left · Front · Front right |
| Halfway up | Left side · Right side | Left side · Center · Right side |
| Low, nearest you | Back left · Back right | Back left · Under the door · Back right |

The **S060, JK3, LMS 4F and BorING's four narrow-gauge engines** default
to six targets. Each throw puts two thirds on the chosen side and one
third in the center of that row before the coal spills. Aim a 6 kg
shovelful back left and 4 kg go to that corner and 2 kg under the door.
For an even round, throw the same amount at each of the six targets.
Other coal engines, including the **LMS 8F** and the **S282** pictured
below, default to nine.

To aim directly at the center of any row, including under the door,
choose **F8 → Firing → Aiming method → Full keypad**. This gives you all
nine targets for the shovel and fire iron. Choose **Grate** to aim at the
coal you can see. On some engines the front is out of sight.
Turning off **Aiming keypad** hides the grid without changing your aim.

![The S282's open firehole with the aiming keypad drawn on it: front left, front, and front right along the top; left side, center, and right side across the middle; back left, under the door, and back right along the bottom.](images/s282-firehole-keypad.jpg)
Rake a bank level with the empty shovel; don't stir it.

**In VR**, your swing sets the landing spot. Push gently to drop coal
by the door or swing faster to reach the front. The blue pulse shows
where the coal will land. The keypad setting doesn't change a VR throw.

**Read the bed and the stack.**

- Bright, even, yellow-white bed, light haze at the stack: right. Burning
  clean with air to spare, the stack shows almost nothing but heat
  shimmering over it.
- Grey exhaust steam: smoke riding in it, the start of black smoke.
- Dark lumps: green coal still catching. Wait before firing more there.
- Black smoke: more fresh coal than the air can burn. Crack the door or fire
  lighter.
- Dull red bed: ash. Shake the grate.
- Dark patch that won't brighten: clinker (see below).

**Wet coal.** Rain soaks the coal in an open tender or bunker, and it dries
again over an hour or so once the weather does. Wet coal catches slower and
spends heat drying, so the fire steams a little less: fire a little more,
lighter and more often, and give each charge time to catch. The overlay's
fire page shows how wet the coal is. Fresh coal from the coaling stage comes
dry. The Hudson's tender has a coal bunker door: keep it shut in the rain
and its coal stays dry.

**Raising steam.** A cold boiler's water must boil before the gauge moves;
the overlay's boiler dial shows its temperature until then. The water swells
as it heats, rising about a sixth of the glass: fill a cold boiler low. The game's Steam
Startup setting speeds up a cold fire (×25 at 100 %). Set it to 2500 % for a
real-time light-up. At a roundhouse stall or engine shed, plug the stand's
blower line into the fitting on the smokebox and open its handwheel a
little as you lay the fire, more as it catches; take it off at about 3.5 bar
and use the cab's blower (the 8F, the 4F, and BorING's 0-4-0 and cab-forward have no
fitting; the 0-4-0 has no water connection either).

Left and right below mean looking toward the chimney. Steam sockets sit low
on the smokebox, usually facing down; water sockets are low on the firebox near the cab.

| Engine | Steam socket | Water socket and landmark |
| --- | --- | --- |
| S282 | Left, low on smokebox | Left, low behind the rear driver |
| S060 | Right, low on smokebox | Left, ahead of the cab below the firebox |
| JK3 | Left, low on smokebox; tilts slightly up | Left, ahead of the cab below the firebox |
| 8F | No steam fitting | Left, low on the firebox below the cab |
| Hudson | Left, low on smokebox | Left, below the cab at the rear of the boiler |
| 844 | Left, low on smokebox | Left, outside the firebox below the cab |
| S484-840 | Left, low on smokebox | Left, below the cab at the rear of the boiler |
| 2901 | Left, low on smokebox | Left, below the cab at the rear of the boiler |
| QJ | Left, low on smokebox; tilts up | Left, plain gray spigot ahead of the cab |

Use a shed or service location; tow a dead engine there if needed.

### Each engine

- **S282:** with the brick arch, the back draws hardest. The grate slopes
  forward, so at speed the fire creeps off the back corners. Keep the
  corners full. Without the arch, watch the front first.
- **S060:** a small box that draws nearly evenly and smokes readily. Keep a
  thin fire, fired light and often.
- **JK3:** a small, long, level 70 kg box with a modest pull to the front.
  Fresh rounds smoke readily: fire small amounts often and keep the front
  covered. Each lifting injector has a short water lever below the small
  handwheel on its body. Open it first, then move the long steam handle on
  that side of the backhead to Prime. When the overflow quiets, move to
  Feed. Either injector can supply the boiler on its own at up to 2.5 kg/s
  at rated pressure. Together they deliver up to 5 kg/s.
- **LMS 8F:** a narrow Belpaire box, sloping at the front and level at the
  back, with a brick arch. Fire thin and often, a few shovelfuls at a time,
  and keep the back corners filled; a heap under the door chokes it. Two
  live-steam injectors, one each side: the handles on the backhead are the
  steam valves, the water regulators are under the seats (the fireman's a
  handwheel, the driver's a handle; anticlockwise opens), and the tender
  water valves on the tender front must be down at OPEN. Water first, then
  steam to Prime, then Feed.
- **LMS 4F:** a small, narrow Belpaire box with a brick arch. Fire thin
  and often. Aim low on each side to cover the back corners and the strip
  under the door. Its boiler is the real 4F's as built, small for
  its cylinders: worked hard for long, the pressure falls back, so ease
  it between climbs. Both injectors' steam handles are high on the
  backhead. The left lifts its own water: Prime, wait for the overflow to
  quiet, then Feed. For the right, open the small water wheel beside its
  steam handle first, then Prime and Feed.
- **NYC Hudson:** the back corners thin out at speed, and the stoker runs the
  right back corner short. Its coal leaves a little more ash and clinker.
- **844:** burns its smoke clean and draws more evenly than most, its arch
  having a generous way over it. Its coal hardly clinkers. The stoker
  starves both back corners.
- **S484-840:** the same firebox as the 844, with ordinary coal. Its stoker
  reaches the back corners.
- **QJ:** a big box with a combustion chamber and arch tubes. Its ashy coal
  leaves more ash and clinker; the stoker runs the back corners short, so
  keep them up by hand, as the real QJ's crews did.
  The triangular six-wheel bank works the stoker jets: master at the top
  middle, front jets at the upper corners, back jets in the middle row,
  and fines at the bottom. STOKER and FEED PUMP are beside the bank;
  compressor, blowdown, dynamo and blower are overhead. The engineer's
  water wheel and steam lever work the non-lifting injector. Start on
  that injector, then use the pump as the feedwater heater warms.
- **BR95:** a hand-fired copper box. Keep the back fuller where the draft
  is stronger. Its coal leaves a little more ash and clinker.
- **BorING's narrow-gauge engines** (the 2-6-0, the 0-4-0 saddle tank, the
  geared engine, and the cab-forward): small, level boxes with a modest pull
  to the front, as the JK3's. Fire small amounts often. Their boilers and
  fires are their maker's, small grates under big cylinders: notch up early.
  One lifting injector each, the cab's lever its water valve beside its own
  steam lever: water, then steam to Prime, then Feed.
- **BorING's cab-forward:** face the rear of the engine to fire it.
  The back of the grate is still under the door. Aim high to reach the
  far end, where the draft is strongest. The coal is beside the box on
  the left.

## Smoke in towns

Keep the stack to a light haze through town passenger districts. White steam
is fine. Sustained heavy smoke earns a warning after a minute, with three
minutes free before an extra environmental fee begins: about $100 a minute,
capped at $500 per engine per visit at standard prices. On an engine you own,
such as a demonstrator, it is billed as that engine's own fee at the career
manager, to pay there. A clean
spell restores the allowance. Fire little and often, give fresh coal enough air, and ease an
overfed stoker; on the 2901, balance oil, atomizing steam and draft. Normal
shovelful smoke and a brief hard start usually clear before any fee.

Standing light-ups on town passenger storage sidings are exempt; designated
service and shed tracks remain free. Reloading or
paying a debt does not reset the visit cap. The controls guide lists the
covered districts and the full allowance rules.

## Keeping the fire clean

- **Wiggle the grate** (a short rock of the fire-dump lever, or Z) every
  10–15 minutes of hard work. It takes the ash and almost no fire.
- **Shake it** (a half stroke) when the fire turns dull and red, ideally
  with the throttle eased. Shaking hard while working throws fire and
  sparks out of the stack. Shaking every few minutes only wastes coal.
- **Clinker** shows as a dark patch that won't burn up. Regular wiggling
  keeps a hard-worked fire clean for about two hours. A thick ash bed, a thin
  forced fire, or stirring with the irons brings it on sooner.
- **Clean a clinkered fire at a stop:** pull the live fire back from the
  front, slice the front and middle with the fire iron, push the broken
  clinker forward, open the drop grate for a few seconds, shut it, spread
  the fire, and fire a few shovels.
- **Empty the ashpan at half full** (the overlay shows it). A full pan chokes
  the fire. Use a service, locomotive parking, shed, or roundhouse track;
  dumping it elsewhere adds an environmental fee (on an engine you own, a fee
  of its own at the career manager). Check the handle's hover
  before opening it. From outside, a bright glow under the engine means clean grates.

## Laying over

When you sleep or fast travel, a standing engine burns fuel and cools for
the hours you are away. A dead fire stays out and the boiler cools. The
watchman takes one order per engine on the tablet's **Fleet** page.

- **Keep the fire in** is the standing order. He leaves a fire that will
  last, banks one that will burn out, covers it with coal as needed and
  feeds the boiler before the water gets low. On oil he lights the burner
  at intervals to keep steam for the atomizer. There is no charge for his
  time. Leave him coal or oil and water. He draws from your engine.
- **Leave as is** if you want to do the banking yourself. A spread fire
  with the damper wide open lasts about half an hour. On oil, sleeping
  shuts the burner off and fast travel leaves it as set.
- **Have steam up** calls the shed crew. Leave the engine at a service
  station on the track through the stands, stop and step off. Check the
  fuel and water, then order steam. Cold or warm, allow two hours by the
  game clock. They hold steam for four more hours or until you board or
  move the engine. If you sleep, they hold it until you wake. Then the watchman goes back to keeping the fire in.
  Labor goes on the engine's fees at the career manager when steam is up
  ($2,500 in a career on an engine with a bill). Fuel and water count as
  usual. Change the order before steam is up to cancel without
  paying for labor.

The automatic fireman keeps his mode. A good bank saves coal even with a
watchman. To make one by hand:

1. **Clean first.** Shake out the ash and clinker, and empty the ashpan at a
   service, parking, shed, or roundhouse track.
2. **Fill the boiler** toward the top of the glass while you have steam for
   the injector. The water shrinks as it cools.
3. **Heap the fire at the back.** With the fire iron, pull the front row
   back, then the middle row; do both again. The front of the grate should be
   nearly bare.
4. **Cover it** with six to ten shovelfuls thrown low, under the door and to
   the back corners. More coal lasts longer.
5. **Shut the damper, the blower, and the fire door.** The damper matters
   most: open, even a good bank is gone in about two hours.

Shut in like that, most of the air slips past the heap over the bare bars.
The fire keeps in on very little coal, but it gives the boiler almost no
heat: expect 1 to 2 bar after eight hours on the S282, and next to nothing
on the smaller S060. Heaping the coal over the back and middle rows holds
more steam (about 4 and 2 bar) but burns two thirds of a full box in that time.

**In the morning** read the water and the pressure, shake the grate, open the
damper, crack the blower, push the live coal forward over the bars, and fire
lightly until it catches. When you wake, a notice tells you how the engines fared.

A fire is never left burning over a bare crown sheet: once the water is near
the bottom of the glass the fire dies down by itself, and the safety valves
hold the pressure. Turn injectors, pumps, and steam fittings off before you
leave. The watchman does his own feeding. An **oil burner cannot be banked**.
If the burner is shut when you return, check the steam and the oil heat
before lighting it.

## Upgrades and how they change the firing

In a career the stock S282 and S060 start in their most basic form: no
brick arch, no over-fire jets, and the S282 hand fired, fed by its
injector alone, with no booster. Buy each fitting at any career manager's
**Upgrades** screen: choose it, put your wallet to the register, and
confirm. From then on every engine it fits has it, the one you're on
included. Sandbox has them all. **Engine → Firebox Upgrades** in the mod's
settings (F8) can fit each always or never instead.

| Upgrade | Engines | Price |
| --- | --- | --- |
| Brick arch | S282, S060 | $20,000 |
| Over-fire jets | S282, S060, once the arch is bought | $15,000 |
| Automatic fire door | S282, S060 | $10,000 |
| Snifting valves | S282, S060 | $8,000 |
| Drifting valve | S282, S060 | $6,000 |
| By-pass valves | S282, S060 | $12,000 |
| Stoker | S282 | $40,000 |
| Feed pump and heater | S282 | $25,000 |
| Booster | S282 | $30,000 |

**Without the brick arch** the gas leaves the box half burnt: about 7 %
more coal for the same work fired lightly, up to 13 % more worked hard,
about 13 % less steam at the most, and smoke after every round. The draft
runs the other way too. With no arch to turn the gas from the back of the
grate, the front draws hardest and burns through first. Keep the front
fuller, fire lighter and more often, and crack the door after each round.
With the arch, fire the S282's back corners heavier. The S060's shorter
arch makes a smaller difference. Keep its fire thin and nearly even. The
arch pays for itself in coal before anything else does: buy it first.

**With the over-fire jets** (the JETS valve beside the blower valve),
steam jets through the firebox sides blow air over the fire and burn the
smoke of a fresh round. You'll hear them hiss.

- **Open them** after firing a round, and standing or drifting with smoke
  showing. Shut them once the smoke clears.
- **Shut them** while the door is open, and when working hard: against the
  full draft they reach only part way across and cost steam for little.
- **Keep the blower on** standing with them open. They take some of the
  grate's draft, and without the blower the fire starves and blows back out
  of an open door.
- With them you needn't crack the door for smoke. They cost a little
  steam, about 2 % of the coal over a run, for a clean stack, and that
  pays off in town: a fresh round standing at a station clears before it
  runs up an environmental fee (see
  [Smoke in towns](#smoke-in-towns)).

**With the snifting valves** (on the steam chests) the engine breathes air
instead of smokebox gas when you drift with the throttle shut. You'll hear
them lift as you shut off at speed and breathe with the beats. Drifting
hooked up then wears the engine about a third as much; drop the reverser to
full gear or crack the throttle to spare it entirely, as without them.
Against the motion they stay shut and change nothing. They hardly ease the
cylinders' braking, which is mostly the cushions' compression.

**With the drifting valve** (the DRIFTING valve in the cab) a little steam
from the turret fills the steam chests while you drift. Shut off, hook the
reverser up toward mid-gear, and open it: hooked up the cylinders draw
little, and its steam fills much of it, sparing most of the wear (all of it
at moderate speed), as a cracked throttle does but for much less steam. In
full gear the cylinders draw more than it gives. On its own it doesn't ease
the braking; with by-pass valves it ends it. You'll hear it hiss. Shut it
before opening the throttle, and before stopping: steam in the chests can
move a standing engine.

**With the by-pass valves** the engine drifts freely in any notch until it
runs fast: shut off, they open by themselves and join each cylinder's ends,
so the pistons hardly pump. On a big engine they take away all the
cylinders' braking up to about 20 mph and half of it at 40; with the
drifting valve open too, all of it at any speed. The engine draws much less
smokebox gas (a third of the wear hooked up). Opening the throttle closes
them with a clunk.

**With the automatic fire door** you fire from the shovel alone. Load the
shovel, turn to the door, and hold jump (Space): its air cylinder fires with
a burst and swings the door open, and the air hisses while you hold the key.
Throw, then let go, and it shuts as the hiss stops; let go before the coal
lands and the shovelful hits the door.
The door stands open only for the throw, so less cold air reaches the fire
between shovelfuls. A door you cracked for air goes back to its crack; one
you left wide open goes shut. It works with the mouse and keyboard,
within about 4 m of the door; while you hold the shovel there, the key
doesn't jump. The NYC Hudson, 844, S484-840 and QJ car packs have this door
as built, with nothing to buy.

**With the stoker** (S282) the fireman shovels only where it runs short.
It feeds steadily as long as you keep the jets set and the engine
working; see [Stoker](#stoker-s282-once-bought-nyc-hudson-844-s484-840-qj).
It runs the back corners and under the door short, smokes if left
feeding standing, and takes steam for its engine and jets. Without it,
fire the S282 by hand as above.

**With the feed pump and heater** (S282) the exhaust heats the water
before it goes in, so each kilogram fed takes about an eighth less heat
once the heater is hot (about seven minutes of working). Start on the
injector, then feed with the pump while working; the pressure holds
better and the tender lasts longer. The injector stays the second feed,
and the one to use standing. See [Water](#water).

**With the booster** (S282) the engine starts about a fifth harder, about
11,500 lb more, for heavy trains and slow climbs. It takes a lot of steam:
build the fire up before you cut it in, and expect the pressure to fall
while it works. Cut it out by 21 mph. See
[Booster](#booster-nyc-hudson-s282-once-bought).

The automatic fireman works the jets, the stoker, and the feed pump when
they're fitted. The booster is the engineer's.

## Stoker (S282 once bought, NYC Hudson, 844, S484-840, QJ)

- **Start** with steam up. Set the stoker lever to Forward, open the stoker
  engine valve, and set the feed to hold the coal steady.
- **Hudson** — the bent handle on the fireman’s left wall moves down for
  Forward, to the middle for Neutral, and up for Reverse. The other engines
  have a floor lever. On the Hudson manifold, the back jets flank the fine-coal
  valve above the two front jets.
- **844 and S484-840** — push the floor lever forward to run, center it
  for Neutral or pull it back to reverse. On the 844, the STOKER wheel
  below the jets and the low wheel beside the blower work the same valve.
  On the S484-840, use the wheel above the jets on the right. On both,
  MASTER is between the front jets and FINES is between the back jets.
- **Jets:** start at master 1.4 bar, front 1.2, back 0.8, fines 0.7. Turn
  the front and fines down as the engine works harder; the draft carries
  coal forward anyway. Check the back row on F6 before adding coal by hand.
- **What each jet does** (each gauge reads its own pressure; MASTER feeds
  them all):
  - **FRONT** (left and right) throw most of the coal up their side of the
    grate, farther the harder they blow: about 1.2 bar lays it from the
    middle to the front, 1.6 reaches the front row, and past about 2.4 it
    banks against the tubeplate and goes over the arch.
  - **BACK** blow a small lane sideways into the back corners: about 0.8 bar
    reaches them. Lower, the coal drops under the door; much higher, it
    spills into the middle.
  - **FINES** spread the fine quarter of the coal evenly over the grate at
    about 0.7 bar. Lower, they fall under the door; higher, they blow over
    the arch. Working hard, the draft lifts some fines straight out of the
    stack whatever you set: cinders, and less heat from each kg.
- **Read the bed and set the jets:**
  - Coal **piling at the front**, sparks and black smoke from the stack:
    front jets down, all the more as the engine works harder.
  - **Front running thin:** front jets up a little.
  - A **heel under the door:** back jets or fines too low, or shut; their
    coal drops off the plate. Open them up.
  - **Back corners thin:** back jets up, or fire them by hand.
  - **Look through the door:** the coal blows off the plate in lanes, the
    back jets' sideways into the corners, the front jets' up each side;
    each jet's steam shows how hard it blows, and the fines catch and burn
    in the air.
- **Wet coal and fines:** a little dampness binds fines and reduces dust
  and cinders. Soaked coal catches more slowly, sticks on the distributing
  table, and can pack the screw. Delivery can slow before a stall. Dry coal
  gradually scours packing away; a short reverse relieves the screw.
  Persistent packing is disabled when jams are off.
- **Match feed to the jets.** More coal needs more jet steam to throw it.
  Ease the feed or raise the jets a little when the coal falls short.
  Turning one jet down affects its own lane; watch where that coal lands.
- **Coal held on the table:** the tablet's Fire page and F6 show the amount
  retained and advise when it needs clearing. Open the door and rake the
  back of the fire with the empty shovel, or slice, push, or pull there
  with the fire iron. This moves coal onto the grate and scrapes the plate,
  even when empty. Reversing relieves the screw, not the table. A hot table
  wears clean as dry coal replaces the wet mixture.
- **After stopping:** with the screw stopped and jets shut, coal stays on
  the table until the jets or the hook move it. A little retained coal
  while standing is normal; it and its water are saved with the engine.
  The automatic fireman attends to loaded tables and a heavily loaded or
  jammed screw.
- **Top up thin spots by hand.** Watch both back corners and under the door
  on the S282, the right back corner on the Hudson and both back corners on
  the 844 and QJ. The S484-840's stoker normally reaches both corners.
- **Don't stoke standing.** With no draft it banks the fire and smokes. Shut
  the stoker and the master jet when you stop.
- **Jammed** (coal stops, gauge pegs): stoker lever to Reverse for a few
  seconds, then Forward.

## Oil (Santa Fe 2901)

- **Oil temperature first.** Keep it at 45–80 °C (110–175 °F). Below about
  20 °C it won't run at all; above 80 °C it sputters and smokes. Run the
  heater strong to warm it, then turn it down.
- **Light up in order:** blower on to clear the firebox, atomizer open a
  little, then throw a burning oiled rag through the open main fire door.
  Open the firing valve a little while the rag is still burning. Never let oil run in with the fire out: lighting into vapor or
  pooled oil flares back.
  On a dead, cold fire, set the fireman **Off** if he keeps the door shut;
  turn him back on once lit. The rag goes into an empty pan. Use the main
  fire door, not the peep hole. If the boiler still has steam, you can use that
  instead of the shed's line.
- **Match the atomizer to the oil.** Open it more as you fire harder and work
  harder. Through the peep hole: smoky orange and spitting means too
  little; steady yellow-white is right; a throbbing drum is too much.
- **Read the stack:** a light grey-brown haze is right and makes the most
  steam. Black is too much oil for the air. Thin white steam is too much air
  and wastes oil.
- **Lead the throttle:** raise the fire just before you open up, cut it just
  after you shut off. A light fire on cold brick blows out if you slip the
  drivers or open the throttle suddenly.
- **Set the stop** for the drifting fire: with the firing valve where the
  fire holds lit with the throttle shut, click it. Then you can cut the fire
  hard to the stop without putting it out. Click again to take it out.
- **Sand the flues** when steaming falls off after smoking, with the
  sand scoop that comes with the engine (it lies on the cab floor by the
  fire door, and comes back there if you leave it behind). Open the
  sandbox lid at the front of the 2901's coupled tender and click the sand
  inside with the scoop to fill it with a quart. Open the peep hole and
  click it with the full scoop to throw the sand in while working hard.
  Black clouds at the stack mean it's scouring. The shovel doesn't sand
  the flues.
- **A dead engine** fires up on the shed's steam at a roundhouse stall or
  engine shed (tow it there): plug the stand's blower line into the
  fitting on the smokebox and open the stand's valve (it feeds the blower,
  atomizer, and heater), warm the oil for about ten minutes, light up, and
  take the line off at about 1.4 bar. The screen says each next step.

## Water

- **Injectors:** with at least 2.5 bar, open the water valve (the S282's
  handwheel, or the injector water lever), then the steam lever to Prime; when the overflow quiets, steam to
  Feed. Opened to Feed too soon, the jet breaks. A hot injector won't take:
  hold it at Prime to cool it. Stopping, steam Off, then shut the water.
- **S282, JK3, and 4F left lifting injectors:** water does not run from the overflow
  with steam Off. Prime lifts it from the tender; wait for it to take hold
  before selecting Feed. Work the 4F's left injector on the steam lever
  alone. On the JK3, use the short water lever on each injector to set
  that side's feed.
- **Feed steadily** with the water valve: it turns down only to about two
  fifths open (a little more at full pressure); below that it wastes a
  trickle of water at the overflow. Run it continuously, set to what the
  engine boils off, and watch which way the glass moves rather than
  flooding and stopping. Before a hard pull carry the water high; on the
  pull, if steam falls short, let the glass come down a little and fill it
  again over the top.
- **Swell and shrink:** boiling hard, the water carries steam and the glass
  stands a little above the water itself. It jumps when you open up and the
  pressure falls, and drops when you shut off, the pressure rises, or cold
  feed goes in. Carry it high enough before shutting off that the drop
  still leaves water over the crown sheet.
- **Keep the tubes clean:** a smoky fire soots them and steaming falls off;
  working hard on a clean fire scours them. Scale grows
  slowly. Both show on the overlay's Water page and count as engine wear.
  Manual repairs leave the soot, scale and boiler water alone. A washout
  clears sludge and removes half the scale. Automatic service at the career
  manager clears the soot and scale and freshens the water.
- **Drifting:** throttle shut, put the reverser down to full gear (or keep
  the throttle cracked). Hooked up, the engine sucks smokebox grit into its
  cylinders and wears, and the cylinders brake it: in mid-gear they pump
  and compress hard enough to slow a light engine noticeably. Full gear
  lets it drift farthest.
- **Allow for stored steam:** closing the throttle does not empty the pipes
  and steam chest. Watch the chest pressure as the engine uses that steam;
  see [Throttle characteristics](#throttle-characteristics).
- **Don't run the tender dry:** nearly empty, a climb or a hard start runs
  the water off the outlet and the injectors lose it until it runs back.
- **Feed pump and heater** (Hudson, 844, S484-840, 2901, QJ, BR95, and the
  S282 once bought): start on the injector, then switch to the pump once the engine has worked a few
  minutes. It feeds hot water and holds the pressure better. Ease it before
  you shut off.
- **Blow down** in short bursts, about three seconds open and five or six
  shut, especially when starting after standing. About a sixth of what you
  feed keeps average water from foaming.
- **Foaming** (the glass bobs and reads high): ease the throttle, open the
  cylinder cocks, and lower the water. Water in the exhaust means it's
  carrying over and can crack a cylinder.
- **Try cocks** (S282 and S060): the three small handwheels on a slant
  beside the glass, top, middle, and bottom. Open one a moment and look at
  its spout: dry steam, clear at the spout with a sharp hiss, means the
  water is below it; a wet white gush with spray falling means it is
  above; at the surface it spits both by turns. Normally the top shows
  steam and the bottom water. They read the same water as the glass, so a
  foaming boiler froths out of them high too. Shut them again: an open
  cock under the water wastes about half a kilogram a second.
- **Blow the glass through** when you can't tell where the level is (a
  full glass and an empty one look alike): crack one of the glass's own
  cocks, the wheels above and below it. The water in it boils and is drawn
  down toward the drain; shut the cock and it comes straight back to the
  level. A full glass falls from the top and comes back; an empty one
  shows nothing, so the water is below it: put the fire out.
- **Why it foams:** the feed brings minerals, and they stay behind as the
  water boils off, so the boiler gets dirtier the more it boils. The Water
  page says how it stands: fresh, a little dirty, dirty (blow down soon),
  near foaming (blow down), foaming. Sludge settles to the bottom while you
  stand, and work stirs it up again. Blowing down keeps the water from
  foaming but never makes it fresh. **Impurity buildup**, beside the feed
  water's quality in the settings, sets how fast it all goes.
- **Wash out** when blowdowns no longer keep it quiet: fire out, blow down
  until the gauge is near zero, plug a shed stand's water hose in, and open
  its valve. The water is fresh again and the sludge gone.
- **Scale** is mineral baked onto the hot plates. It keeps heat from the
  water. A washout removes half the scale and leaves the soot in the tubes.
  Only automatic service at a career manager removes all the scale.
- **Never run low.** A bared crown sheet melts the fusible plug and kills the
  engine (S282, S060, S484-840, 844, 8F, 4F, QJ, BR95, BorING's narrow-gauge engines) or bursts the boiler
  (Hudson, which whistles a warning with an inch left). A repair at a
  service station, or a washout with a shed stand's water hose, renews the
  plug. The JK3 keeps the game's own low-water failure.
- **A damaged engine bursts lower.** Badly damaged, its boiler bursts under
  the safety valve; the overlay warns at what pressure. Keep under it and
  get the engine repaired. The automatic fireman holds 1.5 bar under it.

## Running

- **Notch up at speed.** A short cut-off holds its pressure and pulls hard
  for the least steam. A long cut-off at speed takes more steam than the
  throttle passes.
- **Work the fire to the job.** Heavy pulls at a long cut-off need a strong
  fire and full draft. Drifting needs only a light fire: hold it, don't
  build it.
- **Bailing off moved to [Realistic Brakes](https://www.nexusmods.com/derailvalley/mods/1798)
  in 1.16.2.** Install that optional mod to keep the bail-off feature.

## Throttle characteristics

**The handle controls fresh steam; the chest pressure tells you what is
available to the cylinders.** Opening the throttle fills the spaces between
it and the cylinders. If those spaces have lost pressure, the pull takes
time to build. Closing the throttle stops the supply but does not vent the
steam already beyond it. That steam can keep the engine pulling and beating
as the wheels turn. Reopening before it is used up starts from the pressure
still there.

The throttle's position relative to the superheater changes which spaces
hold that steam:

- **Regulator before the superheater:** boiler → regulator → superheater
  and pipes → steam chest → cylinders. Closing the regulator leaves the
  steam in the superheater and pipes connected to the chest.
- **Front-end throttle after the superheater:** boiler → superheater →
  throttle → steam chest → cylinders. Closing it separates the superheater
  from the cylinders, but the pipes and chest beyond the throttle still
  contain steam.

| Engines | Throttle arrangement |
| --- | --- |
| S282 (provisional), LMS 8F, LMS 4F (provisional), QJ | Before the superheater |
| NYC Hudson (provisional), 844, S484-840, 2901 | After the superheater |
| S060, JK3, BorING's narrow-gauge engines | Existing response; no added superheater steam-storage model |

These fits retain each maker's chest and throttle capacity and add a
separate, provisionally sized superheater circuit. On the S282, 8F, 4F and QJ,
that circuit fills when the regulator opens and runs down with the chest
after closing: allow for a gradual change in pull. A front-end throttle
isolates the charged circuit from the cylinders, so it answers sooner
under comparable conditions. These are tuning profiles, not measured
prototype response times. The S282 and Hudson arrangements remain
provisional.

**Give a change time to take effect.** Open gradually and watch the chest
pressure before adding more throttle. Close ahead of the point where you
want the pull to end. How quickly the engine answers depends on the steam
space, pressure, speed, and cut-off; the mod does not impose a fixed delay.
A long cut-off at speed uses steam quickly and may pull the chest pressure
down even with good boiler pressure. Notch up rather than assuming more
throttle will always cure it.

**Superheater warm-up is a separate effect.** The elements heat up with the
fire and steam flow over minutes. Cold steam condenses more on the cylinder
walls, so a cold engine uses more steam for its work. The tablet or F6's
**Engine** page shows the steam-chest pressure and superheat. Pressure
building after a throttle movement and temperature building as the engine
warms are two different things.

When drifting with the throttle shut, still put the reverser in full gear
or keep the throttle cracked. Stored steam running out does not remove the
wear from drifting hooked up.

Turning off **Realistic cylinders** restores the game's throttle response
and disables the mod's cylinder and superheater behavior.

## Booster (NYC Hudson, S282 once bought)

A small engine on the trailing truck that adds pull for starting and slow
running: about 12,100 lb on the Hudson, about 11,500 lb on the S282. Its
controls are on the wall by the reverser: the IDLING VALVE wheel, the
BOOSTER LATCH, and the BOOSTER gauge.

**Cutting it in:**

1. **Warm it.** Open the IDLING VALVE. The booster turns over slowly out of
   gear, its gauge shows about 2.4 bar, and the valve reads "Idling (latch
   locked out)" with how warm it is. Give it two or three minutes, until it
   reads 90 % or more. Cut in under half warm and it primes: a third of its
   pull for the first ten seconds.
2. **Shut the IDLING VALVE.** It reads "Running". Wait about ten seconds for
   the booster to stop turning.
3. **Set the engine up.** Standing or under 12 mph going forward, reverser
   in the forward corner (66 % cut-off or more), throttle open.
4. **Raise the BOOSTER LATCH.** The cylinder cocks blow for about 20
   seconds, then it pulls. The gauge shows its steam.

**Cutting it out:** hook the reverser back short of 66 %, or knock the
latch down. Cut it out before 21 mph.

**If the latch drops back down:**

- The IDLING VALVE is still open: the latch is locked out while it idles.
- The booster is still turning: wait after shutting the idling valve.
- You're over 12 mph, or rolling backward: it never drives backing up.
- The reverser is short of the forward corner.

A grinding clash means the booster was turning or you were going too fast.

## Quick reference

| What | Target |
| --- | --- |
| Shovelful | 6 kg by default; a few at a time (mouse wheel with the shovel in hand for lighter ones); up to 12 kg while Steam Startup speeds a cold fire |
| Fresh coal catches | about 30 s: fire ahead of the work |
| Wiggle the grate | every 10–15 min of hard work |
| Clean the fire | when clinker shows, about every 2 h of hard work |
| Ashpan | empty at half full |
| Bank for the night | boiler full; coal heaped at the back; damper, blower and door shut |
| Fireman orders | tablet's Fireman page, or F7; Heavy Work Ahead before a pull, Easing Off before stopping |
| Stoker jets | master 1.4, front 1.2, back 0.8, fines 0.7 bar |
| Stoker coal piling | at the front: front jets down; under the door: back jets and fines up |
| Coal held on the table | door open; empty-shovel rake or fire-iron slice, push, or pull at the back; reverse clears the screw |
| Oil temperature | 45–80 °C (110–175 °F) |
| Oil stack | light grey-brown haze |
| Injector | at least 2.5 bar; water open, steam Prime, then Feed; water past two fifths |
| Blowdown | 3 s open, 5–6 s shut; about a sixth of the feed |
| Booster (Hudson, S282) | idling valve open 2–3 min, shut it, wait 10 s; under 12 mph, reverser forward, throttle open: raise the latch |
| Water | middle of the glass |

## Starting a cold coal fire

Bring a free firewood crate and rag tin from an engine shed or the track
where steam engines spawn, or reach into them where they stand (in VR, hold
one and pull the trigger). Set an empty one down beside any of those
supplies and it fills again. Lay four or more pieces of wood together through
the open fire door: look at the doorway and throw them (they fly to where
you look), or aim at the door and use them to lay them on the grate where
you point. A door only partly open may stop a throw. One or two
pieces will not keep burning on their own. Put a rag down, use the oil can
on it, light it with the lighter (open its lid with the mouse wheel, then
use it to strike), and throw or lay it into the box. The wood and rags burn
as one fire, so a burning rag lights the wood wherever each lands, but an
oiled rag that isn't lit does nothing. Coal already on the grate does no
harm: the wood lights it as it burns. The rag burns about three minutes; the
wood catches in under a minute and its flames spread over the pile over the
next minute or two. Coal fired on top of the wood before it catches
smothers the start. Once the
flames have taken all of the wood, cover it with a small charge of coal and
let that catch before adding more. A pile burns down to embers in about ten
minutes, so have the coal on and caught before then. Keep air reaching it. Once the coal
catches, build the bed gradually and let the fireman take over if desired.
