# Changelog

## 1.38.1 (2026-12-31)

- Smoke and steam follow Murphy Branch tunnel arches and stay under roundhouse roofs. If you use Realistic Stack Effects, update it to 1.6.1 too.
- Steam flows around the boiler and cab of the S282 and S060.
- Fixed a loading stall at 86% when a saved coupling would connect a train to itself.
- A loose service hose returns to its stand if ballast buries the entire grip.

## 1.38.0 (2026-12-31)

- At night, an open fire door and nearby yard lamps light the smoke from below. If you use Realistic Stack Effects, update it to 1.6.0 too.
- Adjust stoker jet volume separately from other steam sounds.
- Fixed missing exhaust beats when shortening cutoff.
- The drifting valve upgrade now works on oil-fired S060 and S282 locomotives.
- Gauges and pipes move with the cab when Rearranged changes the S282 layout.
- Fixed a missing Upgrades entry on Career Manager kiosks with Mapify and Career Manager API.

## 1.37.0 (2026-12-28)

- Added Multiplayer Rewrite support. Everyone in the session needs the same version of Realistic Firing. The adapter is included.

## 1.36.3 (2026-12-27)

- The firing manual now shows where to aim on six- and nine-target fireboxes and explains how to throw coal in VR.
- The servicing guide explains which deposits remain after repairs and washouts.

## 1.36.2 (2026-12-24)

- Less stutter from the firebox and smoke, most of all with several steam engines about.

## 1.36.1 (2026-12-24)

- Snow from DV Seasons no longer covers the coal in the firebox.
- The fire iron can slide farther along a shovel mount to clear a nearby wall or floor.
- The firing HUD shows the thickness of the scale on the tubes in place of its weight.
- Manual repairs no longer clean soot and scale out of the boiler. Automatic service still does.

## 1.36.0 (2026-12-23)

- Use Fleet on the tablet to bank a fire or hire a shed crew to raise steam. Parked engines use fuel and water while you sleep or fast travel.
- Check your firing after a run, get advance notice of climbs and find matching hose connections at the shed.
- Relaxed difficulty lets you light the first coal fire directly with the lighter.
- In VR, aim throws with your swing, see the landing zone on the coal and use the fire iron by hand. Valve wheels stop at both ends.
- Fixed the JK3 injector water levers, the S060 injector steam lever and firebox fittings on moved S282 cabs.
- Fixed missing sounds around groups of steam engines and reduced hitches when loading or switching cabs.
- Improved multiplayer crew calls and oil valve control. The General tab now includes Copy bug report.

## 1.35.0 (2026-12-16)

- S060: an oil-burning conversion, bought at a career manager as the S282's is, with an oil bunker in place of the coal, and a firing valve, atomizer and oil heater in the cab.
- S060 and S282: the cab speedometer is a career upgrade, sold at a career manager. Sandbox keeps it.
- Custom steam engines: cab fittings brought up to the S282's, with stands, piping, gauges and controls fitted to each cab.
- JK3: its own injector steam handles work fixed lifting injectors, with Off, Prime and Feed.
- Fowler 4F: the right injector is worked by its water handwheel, and the left is a fixed lifting injector.
- LMS 8F and Fowler 4F: the pressure gauges read 0 psi when cold.
- The cab shop steam valve is gone; the shed stand supplies shop steam.
- The automatic fireman fires and feeds for the booster's steam, and the booster's exhaust goes up the stack.
- AI Engineer can work the injectors on engines without the fireman, such as with Realistic Coal Fireboxes off.
- Fixed a flood of errors, and skipped boiler updates, after the game's loco HUD closed or moved to another engine.
- Stack: the exhaust starts lower in short chimneys, so the plume leaves the stack.

## 1.34.0 (2026-12-12)

- Cab valve handwheels (stoker, jets, feed pump, over-fire jets, drifting valve, blower, oil steam valves, injector water) take two to two and a half turns from shut to wide open, in 1 % steps.
- Stoker: you can hear the engine and jets working, and the jet gauges pulse with each stroke. So do the gauges on Worthington feed pumps.
- Firebox: a thin bed burns visibly whiter, and a banked one duller, with fresh coal dark on top.
- S060: the drop grate works from a lever on the deck plate beside the grate shaker, as on the S282.
- Tablet: new UPGRADES tab lists your engines' upgrades, fitted or for sale with prices. Buy them at a career manager.
- The water in the glass moves with the grade by the boiler's true shape.
- The automatic fireman reads each engine's own gauge glass and stops feeding before it is full. He overfilled the S060 and other engines with a short glass.
- The automatic fireman shuts the blower and damper before he fills the boiler to hold the pressure down, standing or rolling with little steam on.
- The automatic fireman remembers his second injector after a reload. F7 and the tablet show both feeds.
- The over-fire jets appear under "Yours for now" and return to the fireman on a mode change.
- Low-water hints follow boiler pressure and water delivery. Cold-start checklists show the assigned hand pump key.
- Pulling the whistle cord works again after leaving one engine for another nearby. The cord could go stiff and not blow.
- S282: the shed blower connection sits on the smokebox with the second air pump fitted.
- Rearranged S282: the stack chuffs for every set of drivers on the articulated, duplex, and triplex engines, not only the main one.
- Custom maps: steam and water stands, firewood, and rags at the map's roundhouses and repair shops.
- Updated the descriptions of firebox and smoke quality.

## 1.33.0 (2026-12-11)

- S282: cast stands, brackets, and piping for added cab valves; redrawn 1P and 2P stoker manifolds; drifting valve moved to the engineer's side.
- Weathered faces with graduated ticks on added cab gauges.
- Firebox visuals: smoother flame edges, livelier animation, no whole-fire pulsing, no white-hot specks between coals.
- "Firebox quality" simplified to High and Low (saved Medium becomes Low).
- Automatic fireman engages the second injector (or injector beside a feed pump) on long climbs when one feed can't keep up.
- More floor friction on starting firewood, rags, and their containers.
- VR: oil S282 firing valve and peephole cover stay put when released.

## 1.32.1 (2026-12-10)

- The firebox's fire and interior lighting cost much less to draw,
  with the same look.
- Fixed a hitch every two seconds on maps other than the stock one, where
  the mod kept looking for the stock map's engine sheds.

## 1.32.0 (2026-12-10)

**Multiplayer: everyone in a session needs 1.32.0.**

- New S282 upgrade, "S282 two-person cab", free at a career manager's
  Upgrades screen: the cab laid out for a fireman and an engineer. The
  stoker's manifold, the feed pump's valve, their gauges and the reverse
  lever go on the fireman's side, with a second water glass, and the
  boiler pressure gauge moves to the middle where both can read it.
- New S282 upgrade, "S282 second air pump" ($15,000 at a career manager's
  Upgrades screen): a second Westinghouse air pump that fills the main
  reservoir in half the time, for twice the pump's steam. It runs on the
  stock compressor valve with the first.
- New setting, "Blowdown, volume" under Sound (0 to 3): the boiler
  blowdown is louder by default, and 0 silences it.
- Priming with the cylinder cocks shut wears the rings and valves a tenth
  as much as before.
- On a map larger than the stock one, the rings and valves wear more
  slowly to match its scale, and the game's tender multipliers are off: a
  kilogram on the fire takes a kilogram from the tender. The stock map is
  unchanged.
- The fire blows back out of the door less often, and more quietly, with
  the over-fire jets open high.
- The S282's drop grate lever is a copy of the fire-dump lever, in the
  deck plate's second socket.
- Santa Fe 2901: the oil valves are on the cab's own wheels.
- The stack smoke costs much less to draw on the graphics card, for
  higher frame rates with the same look. Plumes out of view cost less too,
  and the smoke fades out more smoothly.
- Fixed the stack smoke in single-pass VR.
- Fixed two of the mod's patches failing to load with Harmony 2.4.3.
- Fixed the S060's injector steam lever sometimes standing off the boiler,
  in front of the left cab window.
- Fixed the INJ STEAM plate and the mod's other cab parts turning magenta
  on the QJ and the S060 when DVSeasons' snow refreshes.
- The S282's air pump leaks now show at the pump, not above the
  smokebox's side.
- Fixed the S282's injector steam handle looking hollow from the
  fireman's side.
- The gauges the mod adds have solid needles, and the FRONT JETS gauge's
  two needles no longer flicker through each other.
- The firebox costs less to draw while its door is shut and out of view,
  for a slightly higher frame rate.
- Switching an S282 retrofit (stoker, feed pump, booster or oil burner)
  no longer needs a restart. A part switched on, or the oil burner
  switched either way, takes effect once you step off; the stoker, feed
  pump or booster switched off comes out at once. In a multiplayer
  session the host's settings at load still stand.
- Closed a gap at the end of the oil burner's heater and atomizer pipe.

## 1.31.2 (2026-12-07)

**Multiplayer: everyone in a session needs 1.31.2.**

- Open cylinder cocks now vent steam from every stroke: a start with the
  cocks open takes more steam, and its beats are a little softer.
- New setting, "Cylinder wear (blows)" (on by default): running short of
  oil, drifting with the reverser hooked up, or priming with the cocks
  shut wears the piston rings and valves. A worn engine blows steam past
  them, a steady hiss between the beats that costs power and coal, until
  a service station repairs it.
- The automatic fire door works on air from the main reservoir: with no
  air it doesn't open, and on low air it swings slower.
- Firewood and rags go onto one pile in the firebox, not into the zone
  you aim at.
- Loose firewood and rags left lying no longer go to the Lost & Found,
  as the supply crates already don't.
- On the S282 and S060, the steam chest gauge shows the drifting
  pressure while the engine drifts.
- The stoker engine's valve takes more mouse travel from shut to full, so
  each 1 % step is easier to set.
- The over-fire jets hiss more quietly, much more so when just cracked
  open.
- Fixed the fire stopping in hard edges left and right, with bare coal
  beyond, when looking into the firebox with your head right at the open
  fire door (Hudson, S282).
- S282: small steam leaks around the engine: the air pump's packing, with
  a puff each stroke, a cold pump's drain, and the turret's valve stems.
  They show most in cold weather.
- When a smoky fire is worked hard, the stack shows white steam beside
  its dark smoke before they mix.
- The heat shimmer over the stack is a little stronger, and it stays with
  a light haze or a steamy stack; only thick, billowing smoke hides it.

## 1.31.1 (2026-12-06)

- Aiming the shovel at the keypad: the open fire door no longer blocks the
  zone you're looking at (Hudson, FEF-3, BR95 and others).

## 1.31.0 (2026-12-06)

**Multiplayer: with "Hot water at every stand" on, every guest needs
1.31.0.**

- New setting, "Hot water at every stand" (Boiler; off by default): every
  shed water stand gives hot water and steam, as the repair stand does.
- The chuffs are heard again on My Name Is BorING's S440NCF-400, where
  they were all but silent after the first beat.
- Fixed the stack smoke not showing on some custom locomotives, such as
  the BR95.
- Fixed the Hudson's injector steam lever moving into the boiler or out
  toward the crew when a QJ came near while it was running. The ashpan
  lever and other added cab parts also stay in place when a cab loads on
  the move.
- The demonstrator S282 and other painted S282s get the new injector.
- No ash fee on the service tracks at the game's service stations, such
  as Iron Mine West's.
- Fixed the readout showing NaN mean pressure and 0 % cut-off on a
  Rearranged S060.
- The booster's readout and latch now say when it is off because
  Rearranged S282 changed the wheel arrangement.
- VR: the oil S282's peephole cover is easier to take hold of and open.

## 1.30.1 (2026-12-04)

- The stack smoke costs less to draw, for higher frame rates with the same
  look. Below 4K, Medium and Low draw the smoke at full resolution with
  fewer particles, which is faster there.
- Fixed a fast engine's beats sometimes dropping a smoke surge.

## 1.30.0 (2026-12-03)

**Multiplayer: the host and every guest need 1.30.0.**

- **A new stack look:** the smoke leaves the chimney as a full, rolling
  column that swells with each beat and holds together behind a moving
  train; coal smoke billows as the steam does.
- The weather's wind no longer blows smoke or steam about inside tunnels,
  and smoke no longer rises through a tunnel's roof.
- The stoker engine's valve turns further, in steps of 1 %.
- Thin coal shows on the grate; the Hudson's, QJ's and BR95's beds fit their
  fireboxes; embers have softer edges.
- The booster has a new exhaust sound.
- On the FEF-3, the blower keys no longer move the stoker valve, which now
  has the Hudson's stoker keys.
- New setting, "Valve text by the crosshair" (On screen; on by default):
  turn it off to hide the names and readings shown when you point at a
  valve or control.
- Shutting an oil engine's atomizer while running no longer puts the fire
  out at once or brings up the cold-start steps.
- The shop shelf shows the firing checklists without stray clinometers.
- Guests see the stoker's coal and jets, and the oil burner's lighting steps.

## 1.29.0 (2026-12-02)

**Multiplayer: the host and every guest need 1.29.0.**

- **Guests take the host's settings.** A guest whose settings differ is no
  longer disconnected: the host's gameplay settings hold for the session,
  and the guest's own come back on leaving.
- A guest's S282s are built as the host's are, coal or oil, with the same
  upgrades.
- A guest's chuffs, the cinders from a shaken grate, and the Fireman card
  follow the host's game.
- Fixed a stream of errors after a guest walked away from an engine's cab.
- **Boiler water gets dirty while you play.** Neglected average water now
  foams after about two hours of moderate work, and scale builds up to
  match. Boiler → Impurity buildup sets the pace; 1 is true to life.
- The overlay and tablet say how the water is in words, such as "dirty ·
  blow down soon". The booklet has a new page on impurities, scale and
  washing out.
- **Double stacks:** the FEF-3 and the S484-840 smoke from both chimneys,
  and their chuffs sound it.
- Smoke gathers under a roundhouse's roof and spreads out beneath it.
- The feed pump has its own sound, from recordings of steam pumps, instead
  of the air pump's and dynamo's.
- The automatic fireman stops feeding once the fire has been out for a
  minute, except to keep the crown sheet covered.
- On oil burners he sands sooted flues once a minute until they're clean.
- Fixed a gap round the S282's oil firing plate that showed the fire.

## 1.28.1 (2026-12-01)

- Fixed two bugs in 1.28.0's nearby cabs. With keyboard driving allowed
  anywhere on the vehicle, or a controller connected, a key such as the
  cylinder cocks' also worked every engine whose cab the mod keeps loaded
  nearby. And boarding one of those engines could blow its whistle.

## 1.28.0 (2026-12-01)

- Realistic chuffs are back, synthesized from each engine's own cylinders
  and steam: every steam engine Realistic Firing fires has its own exhaust
  beat, from a slow start to full speed, where it keeps its cadence instead
  of turning into a rush of wind. Sound → Realistic chuffs turns them off,
  and Sound → Chuff volume sets how loud they are.
- The automatic fireman keeps a stoked fire even across the grate: he aims
  the stoker's jets at each side's thin spots and rakes or hand-fires any
  pile that builds up. He puts the feed pump on soon after you start and
  keeps it on while drifting, and on a black stack he eases the stoker
  instead of stopping it, so the pressure holds on a long pull.
- Firewood crates and rag tins you've set down are cleared once you're
  well away, instead of piling up in the Lost & Found. One stashed in a cab
  or on a car stays there, and the Lost & Found's summon button no longer
  takes it off the engine.
- On Rearranged S282's 2-8-0, the mod's cab controls, the firehole and the
  fire now sit in its moved cab.
- The mod's valves and controls are already in the cabs of the nearest
  steam engines as you walk up, instead of appearing when you board.
  Firebox → Cabs loaded nearby sets how many (0 to 6); lower it if a
  roundhouse full of engines runs slowly.

## 1.27.3 (2026-11-28)

- Fixed the auto fireman falling behind on oil burners such as the 2901:
  after you shut off and opened up again, he held the firing valve near its
  smallest for a long while and closed the damper, so pressure sagged and
  the fire could blow out. He now opens the oil as the engine works harder.

## 1.27.2 (2026-11-28)

- The environmental fees on engines you own, added in 1.27.1, no longer
  come out of your wallet. Each engine's fee now appears on the career
  manager's fees screen as "(engine) environmental", and you pay it there
  like any other fee. It's kept when you save, and its printed fee sheet
  shows the emissions like an ordinary engine's.

## 1.27.1 (2026-11-28)

- Fixed the S282 oil burner not lighting from a burning rag: open the
  peephole cover, then click the peephole with the rag in hand, or throw it
  in. A rag thrown at the shut cover says so.
- **Back to coal** for S282s converted to oil ($10,000) on the Upgrades
  screen: for every S282 when the oil burner was bought for them all, or on
  one engine's own page when it was bought for that engine. The stoker,
  brick arch, over-fire jets and automatic fire door can be bought again
  (any bought before are fitted again). The oil burner's $35,000 is not
  refunded.
- Buying the oil burner, or going back to coal, no longer needs a reload:
  each S282 comes out of the shops where it stands, coupled to its train, as
  soon as it is standing with nobody aboard. A notice says when, or what it
  is waiting for. In multiplayer it still comes at the next load.
- The S282's and 8F's blowdowns are gentler: wide open, a burst takes about
  1.2 % of the glass a second, so three seconds open costs under 4 % of the
  glass, not 6 % on the S282 and 13 % on the 8F.
- Demonstrators and other engines you own now pay Realistic Firing's
  environmental fees for dumping the ash pan outside a service area and
  for heavy smoke in town. The game doesn't bill environmental fees on
  engines you own, so the fee comes out of your wallet straight away, with
  a notice saying what it was for and how much.

## 1.27.0 (2026-11-27)

- **New: the S282 oil burner.** Buy **S282 oil burner** on the Upgrades
  screen ($35,000) and the S282 is rebuilt as an oil burner the next time it
  loads: an oil tank in the tender's coal space, and in the cab a firing
  valve, atomizer, oil heater and a peephole to watch the fire through.
  Sand the flues with the new sand scoop, filled at the sand box.
- The fire iron, sand scoop, Firing tablet, booklets, firewood, rags and
  their crates and tins now have inventory icons in the game's own style.
- Fixed shovelfuls and rakes landing in the wrong part of the fire when
  firing fast: each goes where you clicked.
- Fixed the water glass reading high while the game's Steam Startup speeds a
  cold engine, then falling by up to a fifth during a blowdown.
- Works with Rearranged S282 3.0: the booster, the boiler's water through a
  change of arrangement, and each arrangement's cylinders.
- Fixed the S282 and Hudson's booster latch leaning back at Up, and its
  plates hidden in the S282's cab wall.
- With a camera-shake mod such as Cab Immersion Pack, the aim keypad and the
  control labels stay on what they mark.
- Fixed the shops not stocking with Unity Mod Manager 0.28.2.
- Smoother frame times: less memory churned every frame.
- Fixed the injector steam valves in VR pulling back to Off and then
  jumping to Feed: they now turn freely in the hand and settle at Off,
  Prime, or Feed when you let go.
- The fire-dump lever dumps up to a third of the fire each time it is held
  over; bring it back to center and hold it over again to dump more. A lever
  stuck over in multiplayer no longer dumps the whole fire.

## 1.26.0 (2026-11-23)

- The caboose stove's smoke now rises as thin wisps from its stovepipe.
- The hand pump (hold C) says why it won't pump, and F6's Water page shows
  its rate while you pump.
- Fixed the FIREWOOD and RAGS labels on the firewood crates and rag tins
  showing through everything in front of them.
- Fixed a pause of about a second and a half the first time the Comms Tablet
  showed the Firing app.

## 1.25.1 (2026-11-21)

- Fixed the fireman not working the stoker on stoker engines or the firing
  valve on oil engines.
- The chuffs are the game's own again while the realistic chuffs are
  finished.
- Bug fixes.

## 1.25.0 (2026-11-21)

- **New: a working caboose stove.** Lay firewood and an oiled rag, light the
  rag with your lighter, and the caboose warms; its doors draw the fire up or
  damp it down. **Caboose stove** (F8) turns it off.
- **New: per-locomotive upgrades.** Set **Career upgrade scope** to Per
  locomotive, and the Upgrades screen lists the S282s and S060s you own: pick
  one and buy its upgrades for that engine alone.
- **New: firing checklists** on the tablet's **Check** tab, ticking each step
  as you go, and on paper in a **Firing Checklists** booklet.
- **Show added controls** (F8, or CAB on the Check tab) briefly labels the
  controls the mod adds to the cab. Desktop only.
- **Fewer throws for a cold start:** while the game's Steam Startup speeds up
  the fire, each shovelful is bigger, up to 12 kg, and the fireman keeps a
  thin fire. A full shovelful is now 6 kg by default; saved settings keep
  theirs.
- The advice says when ash builds and the grate wants a shake.
- The gauge glass chokes with dirty water: blow it through, and check the
  try cocks.
- **Superheater care:** shutting off on a hot fire with no steam moving wears
  the elements. Crack the throttle, open the drifting valve, or ease the fire.
- **Boiler thermal shock** is an option, off by default (F8 → Boiler).
- VR, not yet tried in a headset: rake with an empty shovel, pick a smaller
  shovelful with trigger + stick, and hold the trigger for the automatic fire
  door.
- Performance improvements and bug fixes.

## 1.24.3 (2026-11-20)

- **New upgrade: an automatic fire door** ($10,000), for the S282 and S060,
  at a career manager's Upgrades screen. The NYC Hudson, 844, S484-840 and
  QJ car packs have it as built. With the shovel in hand at the door, hold
  the jump key (Space) instead of jumping: its air cylinder fires with a
  burst, the door opens, and the air hisses as long as you hold it; let go
  and the door shuts as the hiss stops. A door cracked for air goes back to
  its crack. Other players hear it too.
- **The chuffs sound like the steam behind them.** Each beat is as loud
  as the steam it lets go: soft hooked up, loud in full gear, and the soft
  and hard sounds blend instead of switching. Each engine has its own
  slightly uneven beat, and a drifting engine pants quietly. The beats echo
  off cuttings, buildings, and trains alongside, ring in tunnels, and lose
  their crispness far off. **Sound → Realistic chuffs** turns it off.
- Starting a fire is more forgiving. The wood and rags burn as one fire, so a
  burning rag lights the wood wherever it lands, and coal already on the grate
  no longer smothers it; coal fired on top of young wood still does. The wood
  fire draws the whole grate's air, so a small engine's natural draft is
  enough. The advice says when a burning rag has no wood or the wood is
  smothered, and the door warns about a rag that isn't lit.
- Firewood crates and rag tins carry a bright yellow FIREWOOD or RAGS label,
  so they stand out from the ground. When a cold fire has no wood or rags at
  hand, the F6 advice names the nearest supply place, how far, and which way.
- Keys for each of the fireman's orders (off, keep it alive, shunting, road,
  next order) and for both calls, under F8 → Controls. None is bound until
  you bind one, and Ctrl, Shift, or Alt can go with the key.
- With Comms Tablet 0.1.4, its Settings app has buttons to give the fire
  iron, firewood crate, rag tin and firing manual.
- The fire iron shows the fire door's aiming keypad, as the shovel does.
- Fixed multiplayer guests finding no firewood crates or rag tins, and not
  being able to light a fire with wood. The Multiplayer mod doesn't share
  loose items, so each player now has their own crates and tins, and a
  guest's wood and rags go into the host's fire. The F8 Equipment buttons
  now work for guests too.
- Fixed the fireman's card reading 0.0 bar for a multiplayer guest.
- Fixed the steam from a shed's hose and an injector's overflow drawing as
  small squares.
- Fixed the coal bed glowing through the side of the S282's firebox from
  outside.

## 1.24.2 (2026-11-18)

- For other mods: readings of the fire, boiler, and engine as the overlay
  shows them, as values another mod can show in its own way
  (`RealisticFiring.Api`; see the GitHub readme).

## 1.24.1 (2026-11-17)

- Fixed: the QJ's left stoker jets now turn in steps like the others;
  they only opened or shut.

## 1.24.0 (2026-11-17)

- **Drifting brakes the engine.** With the throttle shut the cylinders
  pump and compress, most in mid-gear: drop the reverser to full gear to
  drift farther.
- **New upgrades for drifting** on the S282 and S060, at a career
  manager's Upgrades screen:
  - **Snifting valves** ($8,000) on the steam chests lift by themselves
    when you drift, so the cylinders breathe air instead of smokebox gas:
    a third of the wear hooked up. You hear them lift, breathe with the
    beats, and seat.
  - **A drifting valve** ($6,000), a DRIFTING valve in the cab that feeds
    a little steam to the steam chests: hooked up, most of the wear spared.
  - **By-pass valves** ($12,000) that join the cylinders' ends when you
    drift, so the engine drifts freely in any notch until it runs fast,
    and with the drifting valve open at any speed.
- The Santa Fe 2901, the BR95, and the QJ drift on their prototypes'
  by-pass valves, and the 8F and 4F on their snifting valves.
- **The mouse wheel sets the shovelful.** With the shovel in hand, roll it
  back for a lighter shovelful or forward for a heavier one, half a
  kilogram a click from 1 kg up to a full shovel. The size shows under the
  crosshair and on the coal.
- **"Coal per shovelful" is now "Largest shovelful":** a full shovel, and
  what the fireman fires, though never less than 3 kg. In multiplayer only
  the largest has to match.
- **Works with the Comms Tablet.** With the Comms Tablet installed, the
  firing tablet's pages (fire, water, engine, and the fireman's orders)
  are its Firing app, and the separate firing tablet isn't given or sold.
  Without the Comms Tablet, the firing tablet works as before, and if you
  remove the Comms Tablet later, your save gets a firing tablet again.
- **Works with AI Engineer.** When its engineer drives a steam engine, it
  puts the fireman to work (Shunting, Road, or Easing off) and puts him
  back as he was when it hands the engine back.
- **The settings on the Comms Tablet** are grouped like the F8 window,
  with short names and the details as tooltips, and the upgrade rules
  (brick arch, over-fire jets, the drifting fittings, stoker, feed pump,
  booster) can be set there too.

## 1.23.0 (2026-11-15)

- **New: My Name Is BorING's narrow-gauge engines** (S260N-580 1.0.5,
  S040N-270 1.0.1, S0440NG-890 1.0.1, S440NCF-400 1.0.0). The 2-6-0, the
  0-4-0 saddle tank, the geared engine, and the cab-forward get the
  realistic firebox, hand fired, with a lifting injector and its own steam
  valve, a fusible plug, and safety valves set for their fires. Their
  fires, boilers, and engines stay as their maker built them.
- **The cab-forward is fired from the front.** Its door faces forward, and
  the shovel's aim, the firehole, and the grate's rows follow it.
- The 0-4-0 has no shed connections, and the cab-forward no shed blower
  line.
- **Paying an engine's fees clears it with the fire still in.** For three
  minutes after you pay, while it stands, its fire runs up no new fees, so
  you can buy licenses right away. Since 1.20.0 the fees came back within
  seconds and kept the licenses locked.
- **F8 can give you a firewood crate or a rag tin,** full, in front of
  you, for when none is at hand. In multiplayer only the host can.

## 1.22.0 (2026-11-15)

- **New: Emerald's LMS Fowler 4F** (4F 1.1.1, both liveries). It gets
  the realistic firebox, hand fired, with the real 4F's safety valves,
  two injectors worked by their steam handles and the cab's own water
  valves, superheater, and fusible plug, and its boiler sized to the real
  4F's as built. The water valves, at the back corners of the cab, work
  where they stand but don't move when turned; their label shows how far
  open they are.
- **New: try cocks on the S282 and S060.** The three small handwheels
  beside the glass now open, with a spout under each: steam above the
  water, water flashing to a wet white gush below it, and both by turns
  at the surface. An open one under the water drains the boiler. Crack
  the glass's own cocks, above and below it, to blow it through: its
  water boils and drops, and comes straight back to the level when shut,
  so a full glass can be told from an empty one.
- **Fixed: cab parts out of place after the cab reloads on the move.**
  Stepping off a moving engine onto the tender and back could leave the
  S282's injector and the jets, feed pump, and booster controls a little
  off their places, and an invisible wall in front of the firehole that
  stopped the shovel and thrown wood.
- **Fixed:** a firewood crate or rag tin you carried off never filled
  again. Set it down by the free supplies at any engine shed or spawn
  track and it fills within half a minute.
- **Fixed:** wood and rags aimed at the fire door showed no aim. The
  keypad and the zones now show where they'll go, as for the shovel.
- **Fixed:** in VR, a crate's or tin's description said to reach in for
  a piece, which takes hold of the crate. It now says to hold it and pull
  the trigger.

## 1.21.0 (2026-11-14)

- **New: E_noob's DB BR95, a Prussian T 20 tank engine** (BR95 1.0.1). It
  gets the realistic firebox, hand fired, with the real T 20's safety
  valves, two air pumps, feedwater heater and pump, superheater, injector,
  and fusible plug, and its boiler sized to the real T 20's. Its new
  valves and levers sit in its own cab, and its firebox walls show by the
  fire's light.

## 1.20.0 (2026-11-14)

- **New: career upgrades for the S282 and S060.** In a career the two
  stock engines now start in their most basic form, and you buy their
  fittings at any career manager's new Upgrades screen, paying at its
  register with your wallet as for a license. Once bought, every engine it
  fits has it, the one you're on included. Sandbox has them all, and the
  mod's settings (Engine, Firebox Upgrades) can fit each always or never
  instead. **Existing careers start without them too: an S282 that had
  its stoker is hand fired until you buy it.**
- **Brick arch** ($20,000, S282 and S060). Without it the engines burn
  about 7 % more coal for the same work, up to 13 % more worked hard,
  steam about 13 % less at their most, and smoke more after firing, as
  the railways' tests found, and the front of the grate draws hardest
  instead of the back.
- **New: over-fire jets** ($15,000, S282 and S060, once the arch is
  bought). Steam jets through the firebox's sides blow air across the box
  over the fire, worked by a JETS valve beside the blower valve. Open them
  after firing a round, standing, or drifting, and they burn the smoke,
  keeping you clear of town smoke fees; worked hard they do less. They take
  a little steam and some of the grate's draft: keep the blower on when
  standing with them open, or the fire blows back. The automatic fireman
  works them.
- **Changed: the S282's mechanical stoker is an upgrade** ($40,000). Its
  valves appear in the cab once bought. If you had switched the S282's
  stoker off in the settings, it stays off.
- **New: a feedwater heater and pump for the S282** ($25,000). A
  Worthington open heater: the pump feeds the boiler water heated by the
  exhaust, worked by a FEED PUMP valve on the backhead with its gauge
  above; the injector stays as the second feed.
- **New: a trailing-truck booster for the S282** ($30,000). A Franklin
  booster geared to the trailing axle, for starting heavy trains and slow
  climbs, worked by its latch and idling valve by the reverser, with its
  gauge.
- **New: an Upgrades page in the firing booklet and guide.** What each
  upgrade does and how the S282 and S060 fire with and without them.
- **New: an option to light the coal straight from the lighter, as in the
  stock game.** Shovel some coal in and light it at the open fire door,
  skipping the wood and rag; they still work. Off by default; it's under
  Coal fire in the settings (F8). In multiplayer the host's setting applies.
- **Fixed: paying a steam engine's fees at a career manager put its fire
  out.** The service keeps the fire in now, so a hot engine needn't be
  lit again with wood after it.
- Fixed: the automatic fireman sets the damper and the fire door and
  leaves them, where they fluttered in and out, mostly at a stop. He still
  opens the door for each shovelful.

## 1.19.1 (2026-11-13)

- Fixed: steam around the engine follows its valve. A blowdown cracked open
  blows a little and one wide open blows hard, whatever you opened first;
  the same for the whistle, safety valves, dynamo, and a cracked cylinder.

## 1.19.0 (2026-11-13)

- **The fire in the firebox looks far more like a real one.** The coal is
  broken lumps, blocks and slabs with sharp edges, where it looked like
  smooth pebbles. A burning bed glows from its gaps under dark-crusted
  lumps; fresh coal lies on it black, in patches, and smokes. A fire you
  have just fired fills the box with flame, burned-down coke burns short,
  and a fire driven flat out is white and hard to look into. The walls are
  lit by the fire and show their staybolts and soot, cinders fly up through
  the flames, and the flames no longer sparkle with grain.
- **New: a brick arch in the S282's and S060's fireboxes.** Lean in low
  at the door and look up: firebrick over the front of the grate, on two
  arch tubes in the S282 and sprung across the box in the S060. The bricks
  are worn and glow with the fire under them, heating and cooling over
  minutes. The flames at the front stay under them, and under a working
  fire they bend back along the bricks and curl up round the arch's edge.
- **The chimney's exhaust looks more like the real thing.** Each beat's
  steam leaves as a burst that dies away, where it left all at once: at
  slow, hard beats the plume starts at the stack's rim, not some metres
  over it. In damp air its steam is white from the rim up, and a smoky
  start no longer comes out of the stack in two colors.
- **New: Auto smoke quality.** Smoke quality has a fourth choice. Auto
  draws the smoke at High and lowers it only while the game runs under 45
  frames a second with smoke in the air and the lower quality helps, then
  raises it again when the game runs well. High is still the default.
- Firebox quality Medium and Low now draw the flames at half resolution
  instead of thinning them out. On Medium, leaning into the firebox costs
  about a third less than on High.
- Looking into the fire costs less: about 1 ms a frame less on a laptop,
  and leaning in close to a low, smoky fire up to a fifth less.
- The shed stands cost no frame time while you are away from them.
- The steam around the engine is drawn behind the chimney's smoke where
  it is behind it, where it showed in front of the smoke from every side.
- With the fire out or burning low, the inside of the firebox is no longer
  brighter than the cab around it.
- Fixed: flames could show under the cab from outside after the fire
  door had been opened on a smoky fire.
- Fixed (VR): wood and rags can be taken from their crate and tin. Hold one
  and pull the trigger, and a piece comes out on top for your other hand.
  The crate, tin, wood, and rags are carried in one hand.
- Fixed (multiplayer): firewood crates and rag tins appear for every player,
  not only where the host has been.
- Fixed (VR): the S282's injector water wheel stays where you leave it, and
  your hand holds the injector steam lever where you grab it, not at its top.
- Fixed (multiplayer): the host could be told a player's Realistic Firing
  hadn't answered when it had, even after leaving the session. The message
  now says what to check: Realistic Firing missing, or another version.

## 1.18.0 (2026-11-11)

- **New: light a cold coal fire with wood and an oiled rag.** Free firewood
  crates and rag tins stand at engine sheds and beside the tracks where steam
  engines spawn. Reach into one to take a piece and lay four or more pieces
  through the open door. Oil a rag with the oil can, light it with the
  lighter, and throw it onto the wood. Add coal once the wood is burning
  well; a pile burns down in about ten minutes. A burning rag also lights a
  prepared oil burner. The lighter now lights the rag, not the fire itself.
- **New: steam around the engine.** The dynamo, cylinder cocks, safety
  valves, whistle, glands, and small leaks now steam like the chimney's
  plume, by the weather: long white trails on a frosty day, little or
  nothing on a hot one. It needs Custom smoke effects; turn it off under
  Settings, Display, Steam around the engine (restart required).
- **Better frame rates.** The chimney smoke now costs about half as much
  for the engine you are on and far less for engines out of view or far
  away, and no longer gets heavier when the frame rate falls under 60.
  The shed stands no longer cost frame time across the whole map.
- Smoke and steam no longer stay lit by the sun after it has set.
- Picking up a shed stand's coupling now names where its socket is on each
  engine.
- Fixed (VR): the S282's injector steam lever and the 8F's water regulators
  sprang back when let go and had to be held.
- Fixed an error in the log when quitting the game.

## 1.17.9 (2026-11-09)

- Fixed GWI injector levers not priming from their first notch.
- Fixed a recently lit oil fire going out when a save was loaded.
- The oil heater now stops at 110 °C instead of overheating the oil. The next-step line and the fireman say when the oil is too hot, and the fireman no longer puts out a fire whose oil is overheated.
- Fixed steam from a melted fusible plug damping the fire far more than it should at low pressure.
- The next-step line says to fill the boiler before lighting an oil fire, and says when an injector is waiting for pressure.
- Steam locomotives the mod does not list are now left as their makers built them. A new setting, Unlisted steam locomotives (Engine tab), gives them the mod's injectors, boiler water, superheater, and cylinders as before. GWI's 40xx and Manor are now listed.
- Easier to start: the fire overlay is on for new installs, a one-time notice names the mod's keys, and the settings' first page has Relaxed and Standard presets. Long notices now wrap instead of running off the screen.
- Picking up a shed stand's coupling now says where it goes on the nearest engine.
- On screens larger than 3440×1440 and in VR, the firebox's fire is drawn with fewer samples to keep its cost down.
- Multiplayer: guests see the host's fireman setting and can always switch him off, a quick tap of the hand pump can no longer leave it pumping, a guest's exhaust sound and smoke follow the host's engine, and the host is told when a guest's copy of the mod is not answering.
- Loading a save from before the mod, or before one of its controls, no longer logs "Missing save data" errors.
- An error in one of the mod's steps no longer stops an engine's simulation, and one broken cab fitting no longer takes the others with it. After a game update that changes what the mod reads, the mod switches itself off and says so.

## 1.17.8 (2026-11-08)

- Improved access to the S282's brakes and stoker valves from across the cab.
- Pressure hints and firing instructions now use bar to match the cab gauges.

## 1.17.7 (2026-11-04)

- Added support for LittleNiko36's S2102-870 QJ, with its own firing character, stoker controls, feed pump, injector and throttle response.
- Paying locomotive fees now shuts the injector's steam valve along with its water control.

## 1.17.6 (2026-11-03)

- Fixed stoker coal feed relying on stale tender readings in multiplayer.
- Injector overflow sounds are quieter and fade in and out smoothly.
- The firing guide and manual now include a compact table for finding each engine's shed hose connections.
- The 2901's flue sand now comes from its tender's working sandbox, replacing the extra box on the cab floor.
- Added smoke-nuisance fees for sustained heavy smoke in town districts, with a warning, a long grace period, and a modest visit cap.

## 1.17.5 (2026-11-02)

- The S282's cab-mounted injector now lifts water with priming steam instead of drawing it by gravity.

## 1.17.4 (2026-11-02)

- Added Lilla's S282 injector model with a working water wheel and steam lever.
- Emptying the ashpan outside service, shed, or roundhouse tracks adds an environmental fee.
- The fireman stops the stoker for smoke or high pressure, builds reserves more gradually, and takes longer rests between shovel rounds.
- Fireman displays and the hand-pump notice now show the same pressure as the cab gauges.

## 1.17.3 (2026-11-01)

- The fireman eases preparation for a climb near the safety valve and stops unnecessary shovel rounds.
- An empty oil pan accepts the lighter. Lighting instructions explain the main fire door and fireman controls.
- Faint chimney smoke fades out instead of disappearing at the cutoff.
- Multiplayer hosts can hide RF's screen displays and aiming helpers for everyone, while keeping the physical tablet available.

## 1.17.2 (2026-10-31)

- Throttle response now follows each supported locomotive's steam circuit.
- Added a firing manual page explaining throttle response and stored steam.
- The firing manual and steam kit's tablet are given once per save. Discarded copies stay discarded.
- Fixed the overlay showing no water or pressure with Realistic injectors off.

## 1.17.1 (2026-10-30)

- Fixed the fire showing through the locomotive body in external views.

## 1.17.0 (2026-10-30)

- Added an illustrated firing manual with a clickable contents page. Steam
  starting kits include it; in an existing save, use F8 → Controls → Equipment
  → Give firing manual.
- Shed hoses return after reloading a save. Empty, unfired boilers cool during
  play and sleep or fast travel, allowing a cooled boiler to refill from a hose.
- Added a low-water alarm volume slider. The whistle follows steam pressure;
  the low-water indication remains active when muted.
- Medium and Low firebox quality reduce coal geometry and surface updates.
  Unseen fireboxes do less work while keeping their firelight.
- The JK3 and 8F fireman can operate the right injector with realistic
  injectors turned off.
- Heat shimmer draws before smoke and shares TurboTurbo's screen copy.

## 1.16.3 (2026-10-28)

- Fixed duplicate chimney effects accumulating when a locomotive's particles were refreshed, adding smoke and slowing the game down.
- The fireman's water-level reading and holding target now match the cab glass and F6, including on the JK3.
- A warm afternoon's exhaust now keeps a short white steam at the stack instead of none.

## 1.16.2 (2026-10-27)

- Bailing off has moved to the Realistic Brakes mod.
- Coal, lumps, and embers transition more gradually into and out of white heat.
- The settings menu now uses tabs, clearer explanations, units, and restart labels.
- Fixed the tablet's VR orientation after inventory and distance grabs, and errors when touching its tabs.
- Added a Fireman page to the tablet with orders, engineer's calls, status, and warnings.
- Wet coal and fines affect stoker feed, load, packing, and jet throw together. Retained table coal is saved and can be cleared with the shovel or fire iron; the automatic fireman attends to it too.
- Between two locomotives, the tablet, overlay, and controls follow the engine you were last in.
- Smoke keeps its spread when a train slows. Smoke left behind is no longer pulled along as though it were still inside the stack.
- Medium and Low smoke quality fade out faint smoke sooner to reduce long trails; High keeps its existing appearance.

## 1.16.1 (2026-10-27)

- The hottest coal fires now reach white-hot brightness across the coal,
  embers, and flames. The layers beneath the lumps follow the same surface.
- Small bed flames are shorter and form more connected groups.
- Dense firebox smoke absorbs more light and obscures the fire and walls.

## 1.16.0 (2026-10-26)

- Optional Realistic Stack Effects integration hands chimney drawing to that mod and feeds it the realistic fires through a separately loaded add-on. Without it, Realistic Firing keeps its own plume.
- A held and mountable firing tablet uses the stock gadget, inventory, shop, and save systems. Fire, Water, and Engine pages share F6 readings while retaining each tablet's page independently.
- Starting kits containing the shovel include a tablet; the stock inventory safeguard checks all saved storage before adding a missing one.
- The tablet has a 16 mm shell, sliced button and grid borders, and a cached mipmapped screen released while out of view. Desktop held tabs use mouse mode; F6 remains optional.
- Independent firebox quality presets halve or quarter open-door volume sampling. High retains full detail; shut-door sampling, light, coal, and animation keep their existing budgets.
- Stoker front-jet gauge hands use red for left and blue for right, with matching face labels.

## 1.15.0 (2026-10-26)

- The firebox uses a volume for flames and smoke, a simulated airflow, and a heap of coal lumps. Flame sources follow gas burning over each grate zone; the bed and walls share the fire's palette. Small flames keep their roots and vary in height, with sharp edges and moving folds.
- A shut door retains a reduced fire render (24 ray steps, airflow and source uploads at 4 Hz), while the Unity point, fill, and bounce lights share the fire sources' radiance. Daylight reaches a cold box through the calibrated open firehole.
- Stoker steam uses five pressure-driven, continuously animated streams in one mesh (`StokerJetStream`, `StokerJet.shader`). Coal lumps, burning fines, and dust retain their separate effects.
- `SmokeQuality` lowers plume resolution and particle count; VR and forward rendering use fewer particles. The plume composes with nearby steam, and its billows hand off to wisps earlier at speed.
- The bed's mesh, relief, and coal-lump uploads wait while unseen; nearby shut doors keep their fire render and per-frame motion controls, with reduced source/airflow updates. The fire step, tended-car lookup, and offscreen plume enumeration avoid recurring allocations. Plume-owned materials are destroyed with their plumes, and coal stores use weak keys.
- Gear B keys control the 2901's atomizer. The S060's injector has the next larger capacity and a wider turn-down range.
- Shovelfuls always use the selected real mass; old stock-size settings reset to 3 kg. Extinguishing or dumping clears the fire's ignition state.
- The fireman accounts for auxiliary steam demand while standing. A hot boiler blown dry no longer bursts during an unpressurized refill. VR hands can take shed hose couplings without their stand attachment fighting the grab.

## 1.14.0 (2026-10-24)

- The 2901's firing valve takes a stop (`FiringValveStop`, `FiringValveStopClick`): a click sets it where the valve stands and the oil never drops under it (`OilFeed.FiringValve`); another click takes it out. The fireman works above it and takes it out to shut the valve. Saved with the oil firebox (`rfValveStop`); in multiplayer each machine keeps its own, and a client's feed joins its firebox whichever is built first.
- `Settings.SteamVentVolume` sets the volume of steam blowing off: a melted fusible plug, an injector's overflow, and a shed's open steam hose.
- A deleted tender's tank is dropped before the injectors read it (`InjectorRig`).
- Every heat shimmer draws after the smoke from one named screen copy (`HeatHaze`, `_SharedGrab_Transparent1`): one grabbed before the smoke cut a hole through the plume.
- Each puff leaves a frame's travel back from the lip: Unity moves a particle emitted now by its velocity before drawing it, so a moving train's plume led its stack.
- The plume is lit by the sun and the sky's ambient light (`ChimneySmoke`), as one volume (`PlumeVolume`: the particles' opacity gathered into a grid, its shade from the sun and its outward way), a moonlit gray at night, and fades within a few meters of the camera.
- Thick steam and dense black smoke are drawn as six-way lit rolling puffs (`make_rolling_steam.py`), upright to the world, handing off by age (sooner for a light beat) to 1.13's wisp flipbook with its relief baked in (`smoke_wisp_baked.png`), each wisp its own row and slowing turn. A puff's thin edge on the plume's silhouette frays into its wisp's strands (`PlumeAloft.ExtraOf`, measured across the plume at its own age).
- Smoke's opacity is shared by the particles overlapping it, by the emission rate as each left (`PlumeAloft.Drawn`), so a well-fired engine's light haze stays light. A thinning wisp grows only as much as its strands' reach shrinks (`PlumeAloft.Thinning`).
- The blower's jet makes white steam in cool or damp air (`PlumeModel`), and a standing column rises more slowly.

## 1.13.9 (2026-10-20)

- Superheated steam fills the cylinders by volume (`SteamCylinders.SuperheatedVolumeRatio`: Callendar's equation, fitted to IAPWS-IF97 within 0.54 % from 10 to 25 bar and up to 400 °C), after the walls take their share of the superheat (`SuperheatAtCutoff`); the ports pass in proportion to √(p·ρ).
- `BoilerFit`: the Hudson's, FEF-3's, S484-840's, 2901's, and 8F's burn times set so the fire's most heat makes the prototype's tested evaporation at 2.6 MJ a kg (`FireboxParameters.BurnTimeFor`); the box and its efficiency stay the maker's.
- `FireboxParameters.EfficiencyAt`: the efficiency falls in a straight line from `LightFiringEfficiency` (0.8) to the maker's at the most, for the coal fire, the oil fire, and `AutoFireman.RateFor`.
- `SafetyValveFit` capacities resized to the standing fires on the sized boilers and the new curve.
- An oil fire's beats take the tuning's haze share as a coal fire's do (`PlumeModel.BeatHaze`).
- The plume's cloud sorts far to near, with a dark puff's soot core drawn in it (`ChimneyPlume`).
- The fire iron keeps the shovel's `ShovelMountAnchor`, so the shovel mount's sliding snap point takes it.
- A seating bench for a new engine's added parts, development-only (`Settings.DevSeatingKey`, unbound, never in the menu).

## 1.13.8 (2026-10-19)

- The fireman judges the water as it would stand level (`FiremanReadings.GlassTilt`, the game's glass shift from the boiler's pitch, `BoilerWaterRig.GlassTiltNow`) and bounds his goal by the steepest climb and descent within the water's lead (`GlassTiltHigh`, `GlassTiltLow`): under `GlassTop` (0.9) on the climb, over `GlassLeast` on the descent.
- A shed hose hanging on its stand runs its rope only within 15 m once it has settled (10 s hanging); one in use keeps 150 m (`ShedStands.SleepFar`).
- `CarNames.LogName`: a car goes by its livery until the game numbers it, so the log no longer reads `TrainCar.ID` early.

## 1.13.7 (2026-10-18)

- The S060's engines take the stock engine's steam a stroke too (`EngineCylinders.MarkStockSteam`): already without wet walls, its clearance took 1.25 to 1.45 times it at 10 to 20 % cut-off.

## 1.13.6 (2026-10-18)

- The JK3's engines take the stock engine's steam a stroke (`SteamCylinders.StockAdmission`, `EngineCylinders.MarkStockSteam` by livery): the model's clearance and condensation took 1.5 to 1.9 times it at 10 to 20 % cut-off, more than its boiler was balanced for. Pressures, torque, and valve events stay the model's.

## 1.13.5 (2026-10-18)

- Working lightly (under 40 % of full work heard), the fireman closes the damper over his mark building for work ahead too (`AutoFireman.Blower`, `LightWork`); standing builds keep it open for the blower.

## 1.13.4 (2026-10-18)

- The plume tuning window that came along in 1.13.3 is off: no menu entry or default key (`Settings.DevPlumeTestBedKey`, unbound), and its saved tuning is not restored unless that key is bound.

## 1.13.3 (2026-10-18)

- The exhaust's white from the air's temperature and humidity (`SteamCloud`, `Psychrometrics`, `PlumeAir`): each dilution's heat and water balanced as the steam, a share of the fire's flue gas, and the air mix, its thickness seen across forming and evaporating as the air mixes in (`12 × U^(1/3) × t^1.3`); its thickest against a cool, damp reference scales the steam's depth (`PlumeModel.Weathered`).
- The air: a season setting's day at the game's hour, damp in the rain (`PlumeClimate`), or DV Seasons' temperature when it runs, read by reflection (`SeasonsMod`). The mod's ambient (`Ambient`) gives DV Seasons' temperature to a cold boiler's water and steel, the tender's water and oil (`OilFireInputs.AirTemperature`), and a shut injector; without it each keeps its value. The adapter check finds DV Seasons' state and the stock boiler's one outside temperature.
- A coal fire's beats carry its haze (`PlumeModel.CoalPuffHaze`, "haze in a coal fire's beats" 0.5).
- The stack's bore and outside radius read from its rim; particles at least the bore wide through the neck and spreading on (`ChimneyPlume.Least`), held from hanging beside the stack (`Widest`), narrowed while fast by their speed through the air, growing as they thin to keep their width through the shader's fraying (`PlumeAloft.Thinning`); smoke emitted in the stack shows at once.
- The train's wake 0.3 of its speed over 1.5 m (`PlumeTuning.WakeCarry`, `WakeDepth`); the plume's systems in a fixed draw order (`ChimneyPlume.DrawnBefore`); the jet's streaks colored by their age.
- The heat shimmer's bend set from code (2 % of the view), widening with the hot gas and weakening as it widens, living about 3 s.

## 1.13.2 (2026-10-17)

- The fire iron's lookup is redirected inside Skin Manager's item loaders too (`SkinManagerFireIronLoading`), which make every shop and saved item in its place of the game's own load; Realistic Firing loads after Skin Manager. A game method with no load to redirect is a note where Skin Manager covers it, otherwise a warning naming the other mods patching it. The adapter check patches an installed or given Skin Manager first and reads back the combined code.

## 1.13.1 (2026-10-17)

- A stoker whose tender port reads no coal takes the tender's coal pile's (`RealisticStoker`, its coal reached, source, and direction exposed).
- The oil fireman runs no more oil than the atomizer's steam atomizes (`OilFire.AtomizableOil`, `AutoOilFireman`), asks for at least one 2.5 % notch, and a hand counts a control it wants open that sits shut as stuck (`FiremanHand`).
- The fireman throws the stock shovelful with the setting at 0 (`FiremanRig.ShovelfulMass`).
- The fireman's state every half minute while the player is away, with the status log on (`FiremanRig.LogAway`); a yielded control is always logged.

## 1.13.0 (2026-10-17)

- Shed water hoses (`HoseKind.Water`): a water stand beside each shed stand (`ShedStands`, each shed's place in `WaterBySite`, single stands in `WaterByStand`), its 15 m hose's Boss coupling and clamp scaled half as big again (`HoseKind.Scale`); each engine's filling connection seated per livery (`ShedConnections.WaterSeated`, `WaterFittings`, its plug cock turning with the hose). The rig washes a cold boiler out once a plugging and fills it by the valve's opening (`InjectorRig.StepHose`); the F9 key and `WaterPoints` are gone. Water runs from an open hose (`HoseWater`).
- Direct steaming at the three big roundhouses' repair stands (`Roundhouse.RepairStall`): hot water at 180 °F and the plant's 150 psi steam through a second handwheel (`ShedStands.MakeRepairStand`, `SteamValveStem`), its flow choked by Napier's rule and falling to none at the plant's pressure, as fast as the start-up boost (`InjectorRig.StepDirectSteam`), held off with the glass at 95 %, its water no feed for the boiler's solids (`BoilerWaterRig.AfterFeed`); the plant's water and coal added to the loco's debt tracker (`PlantFee`).
- A shed hose in an engine's connection gets a trigger grip out past the engine's colliders (`HoseGrip`); the coupling's hose sleeve is gone.
- Valve-only stands in the multiplayer sync (`ShedNet.RegisterValve`); the hose's state in the client mirror.
- Patches applied a class at a time, failures named (`Main.PatchEachClass`).
- Oil: pooled oil drains from a cold pan and the box counts clear under half a flareback's fuel (`OilFire.SafeToLight`).
- The JK3's ashpan rod drawn without its hanger (`AshpanLever.DropHanger`).

## 1.12.0 (2026-10-17)

- Shed blower lines (`Shed/`): a stand at each of seven roundhouses' 48 stalls and at six engine sheds (`ShedStands`, set on the floor under it as the shed loads), each a copy of a service station's diesel hose (`ShedHoses`: its own rope mesh, 81 points over 12 m, the station's runtime parts stripped, its texture scaled with its length) with a handwheel valve; each fired engine's Barco fitting seated per livery (`ShedConnections`; the S060's on the right, none on the 8F); the fittings built as turned meshes with seamless grime (`FittingMesh`, `FittingGrime`, `BlowerFittings`: Barco body, Dixon Boss coupling, gooseneck clamp); points held on raised ground between the rope's job and its mesh's (`HoseGround`, a prefix on `RopeMeshGenerator.Schedule`); steam from an open line (`HoseSteam`); a plug fallen under a floor put back (`StandPlugWatch`); far hoses' solvers paused. House steam drives the blower (`BlowerFit.NozzleSteam`) and an oil burner's atomizer and heater (`RealisticOilFirebox.HouseLine`); the service track's steam line and its key are gone.
- The game's firebox sparks are off on every engine (`FireboxFlames.KeepSparksOff`).
- The fireman fires in step with the start-up boost (`AutoFireman`, `FiremanReadings.StartupMultiplier`) and keeps the feed pump turning light (`AutoFiremanBase.PumpLeast`).
- Each step of a car's setup is guarded and logged (`SetupGuard`).
- Smoke tints the steam (`PlumeModel.SmokeTint`), a clean coal fire clears its stack (`PlumeModel.CoalClearStack`), heat shimmer (`PlumeModel.Shimmer`, `HeatHaze.shader`), and the plume sorted as if at the stack (`ChimneyPlume.SortAtStack`).
- A renewed boiler's steel starts as hot as its water (`BoilerWaterRig`, `BoilerMetal.Settle`).
- Wet coal (`CoalMoisture`, `CoalStore`; the Hudson's bunker door keeps the rain off).
- The stoker manifold's plates hang from their valves (`StokerCab.HangLabel`).
- Unity Mod Manager's update feed (`repository.json`, `Info.json`'s HomePage and Repository).

## 1.11.2 (2026-10-16)

- Aim by the keypad or the grate (`Settings.Aim`, `ShovelAim`): the grate follows the look to the drawn bed (`ZonedCoalBed.TryAim`, the 1.8.1 walk), taking the keypad's zone without its keypad where the look never passes over the bed.
- Fit each fired engine's air pumps from its prototype (`AirPump`, `BlowerFit.FitAirPump`): two 8½-in. cross-compounds (124 L/s of free air, 0.38 kg/s of steam, full from 12.5 bar) on the Hudson, FEF-3, S484-840, and 2901, one 9½-in. (18.4 L/s, 0.18 kg/s, full from 10 bar) on the rest; the UP 4-8-4s' main reservoir 1,491 L, set on the brake system too.
- Fit each fired engine's safety valves from its prototype (`SafetyValveFit`): lifting at its working pressure (the FEF-3 and S484-840 at 300 psi, the 8F at 225), reseating 0.2 bar under, passing 1.25 times the steam of its standing fire.
- The fireman holds 1.5 bar under a damaged boiler's burst pressure (`FiremanReadings.BurstPressure`, `AutoFiremanBase.BurstMargin`); the overlay warns when it is under the safety valve (`FiringAdvice.Bursting`).
- The firing guide and the overlay say how to sand the flues: load the shovel at the sand box, throw it through the peep hole.

## 1.11.1 (2026-10-15)

- Draw the aiming keypad by default (`ShowAimKeypad`), and turn it on once for settings saved before (`DefaultsVersion`).

## 1.11.0 (2026-10-15)

- Aim the shovel, rake, and fire iron by where the look crosses each cab's fitted firehole (`FireholeOpening`), in thirds as a keypad, held to the hole's edges, while the look is on the game's door target; drop the 1.8.1 bed aim. A setting draws the keypad on the hole (`AimKeypad`).
- Aim VR lumps by their flight: before the fire's trigger counts a lump, follow it against the cab under gravity in the bed's frame to where it lands (`ThrownCoalPatch`).
- Size each engine's injector to feed its whole boiler (Baldwin's sizing by cylinder bore; Sellers' capacities): S282 No. 12, 6.0 kg/s, its least halved as one lever for two; S060 No. 7, 2.1; JK3 2.5 each; 2901 12.6.
- Soot the tubes from a coal fire's smoke and scale the boiler from the feed's solids (`BoilerFouling`), keeping their share of the heat from the water, charged as mechanical powertrain wear and cleaned by its repair; a washout loosens half the scale.
- Wear the engine drifting with the throttle shut and the reverser under three-quarter stroke (`Drifting`), with overlay advice.
- Lower a cold boiler's level by its water's shrink below 100 °C (`ColdWater`).
- Cut the injectors' water when a nearly empty tender's water runs off its outlet on a grade or under acceleration (`TenderOutlet`).
- Throw the stoker's coal from 0.093 m under the foot of each cab's firehole.
- Hand over a bought fire iron the shops' coroutine could not make, from the template at the shop's counter, rather than refunding it; rebuild the template if destroyed; warn when the purchase lookup finds no load to redirect.
- Let the cursor's ray pass the 2901's firing valve to the burner's valves behind it (`FiringValvePassThrough`), and size the loose-wheel valves' grip and hover spheres to the wheel drawn.
- Scale the feed pump's sounds by a volume setting.

## 1.10.0 (2026-10-15)

- Draw hardest at the back of the grate under a sealed arch (typical back 1.12, front 0.88 from 0.9, 1.12; Acker, RME Apr. 1930: the front pulled 70 % of the back); the S060, 8F, and FEF-3s milder, the JK3 unchanged. Lower the stoker's working front jets to 0.6 and the fireman's easing to 0.1.
- Keep a cold boiler's water at 25 °C when the game makes it (it made it saturated at 1 bar) and save it below boiling (`rfWaterTemp`); show the water's temperature on the overlay's boiler dial until it boils.
- Give the boiler its steel (`BoilerMetal`): 2.5 kg a kg of water at 490 J/(kg K), following the water over 20 s.
- Stand the glass above the water by the steam in it (`BoilerSwell`): up to 0.05 of the boiler at full steaming, less what the feed condenses, plus 0.2 per bar/s of falling pressure (at most 0.04 either way); the crown sheet goes by the water alone.

## 1.9.1 (2026-10-15)

- Hold the plume under a tunnel's roof: sample the game's per-track ceiling height (`RailTrack.SampleCeilingHeight`) every 2 m of the stack's travel into a grid in the cloud's space; under a roof a particle rises to it, spreads along the bore as a ceiling jet slowing over 20 s, and is held between assumed walls of a 5 m single-track bore, the bore's air moving with the train at 0.3 of its speed; the jet and cinders stop at the roof over the stack.
- Shorten the plume particles' life from 300 s to 240 s.

## 1.9.0 (2026-10-14)

- Draw the stoker's spray: procedural coal lumps lit by the fire, burning fines carried in by the draft, and the jets' steam, thrown from under the door into the firebox; stop it with the door shut and open on it in full flow. Add the stoker's operation to the firing guide.
- Draw the fireman's orders on the fire overlay's card (the overlay's type, plates, and boxes shared in `OverlayStyle`): order and call plates, rows read once a second, warnings in the next-step box, and a small card when put away.
- Fit each fired engine's steam air pump to period steam (0.08 to 0.26 kg/s flat out, not the game's 1 kg/s) and send its exhaust through the blast pipe at the exhaust's entrainment.
- Hide a CCL engine's stock flame, on a child of the fire object, under the bed's flame cards.

## 1.8.1 (2026-10-14)

- Aim the shovel, rake, and fire iron where the look meets the drawn coal (followed into the firebox in the zoned bed's frame), falling back to the door aim without a bed.
- Say the firebox is full when the shovelful does not fit, at the click and at the throw.

## 1.8.0 (2026-10-14)

- Support Emerald's LMS 8F 1.2.1: the zoned fire on its turned coal pile (the bed built in a frame of the pile pivot's axes taken across, up, and along the car; a mesh turned under its pivot measured by its corners), its two-valve injector graph, blower, superheater, and fusible plug. Its cab handles become the injector steam valves, stepping Off, Prime, Feed one notch a wheel click; the cab's under-seat regulators are cut from the cab mesh and turned as the water regulators; the tender-front handles work saved tender water valves.
- Show every pressure in bar.
- Move the default keys off every key the game binds (Ctrl crouch, F cab places): F6 overlay, F7 fireman, F8 settings, F9 hydrant, F11 steam line, Z grate shake, C hand pump; move keys still on the old defaults once.
- Read the overlay's glass over each cab's gauge-glass span.
- Lay the model's reference bed, burning, at loco start-up.
- Stand the flame cards on the drawn bed; fit the overlay's next step in its box; trim the settings menu; tell a multiplayer guest on another version why before disconnecting.

## 1.7.5 (2026-10-13)

- Give every shader a single-pass stereo variant on the mod's own keyword (Unity strips its own from a bundle built without VR), switched on for single-pass stereo cameras; ship the two surface shaders as patched generated code.

## 1.7.4 (2026-10-13)

- Superheat the steam: each fired engine's prototype superheater (Type A or E), building with the fire and the steam drawn and lagging by minutes; steam short of superheat condenses on the cylinder walls (Goss's tests, Heck's formula). The JK3 stays saturated and the S060 is exempt.
- Keep an injector feeding when its engine loads from a save.
- Seat the S282's injector steam lever at a fixed offset from its handle instead of by a ray; cast the other cabs' rays in the car's physics pose.
- Lay out the Hudson's booster procedure in the firing guide.

## 1.7.3 (2026-10-13)

- Free every shop register when the game fails to hand over a purchase: deliver what was made, restock and refund the rest, and log the exception.

## 1.7.2 (2026-10-12)

- Find the service stations once a scene, and check them only while shop steam is wanted, instead of searching the scene every second for every oil engine.
- Redraw only a dial's needle when it moves, not its whole face.
- Hook the fire iron's shelf tag up on registers that were already on.

## 1.7.1 (2026-10-12)

- Redesign the fire overlay as a card: fire, draft (with the smoke's color), glass, and boiler dials over Fire, Water, and Engine pages, with the next step in a fireman's words.
- Keep a cold, empty grate dark, and draw the bare grate where no coal lies.
- End the game's wagon pool cleanly when a wagon fails to build, so a save no longer hangs while loading.
- Sync physics before placing cab fittings, so the injector steam lever no longer lands inside the boiler.

## 1.7.0 (2026-10-11)

- Split the injector into a water valve and an Off / Prime / Feed steam lever on the S282, S060, JK3, Hudson, 844, S484-840, and 2901.
- Size each fired engine's blower and natural draft from period practice.
- Show each step of firing up a cold oil engine, and accept any service station with water, loco parking track, or roundhouse stall for shop steam, the hydrant hose, and washouts.
- Give the JK3 its own firebox character.
- Find Multiplayer 0.1.16 cab controls by their port feeders, including both JK3 injector handles, and ignore interior-unload notifications.
- Resolve fire-iron prefabs only when restoring saved items or spawning purchases.
- Keep effects and fire-iron assets intact through main-menu bundle cleanup.

## 1.6.1 (2026-10-11)

- Leave the B&O C-16 entirely stock, including its injectors, boiler water, and cylinders.

## 1.6.0 (2026-10-11)

- Add an automatic fireman for coal and oil engines.
- Support JK3 1.0.1 with independent left and right injectors.
- Size injectors and feed pumps for each locomotive.
- Renew melted fusible plugs through pit-stop repairs or settings.
- Keep smoke and firebox effects working after returning to the main menu.
- Fix oil fuel limits, saves, multiplayer state, hydrant hoses, and S282 coal-bed placement.
- Widen the exhaust jet at the stack.

## 1.5.0 (2026-10-10)

- Add realistic oil firing to the Santa Fe 2901, including atomization, oil heating, shop steam, flue sanding, and a feedwater heater.
- Add realistic cylinder valve events, expansion, compression, and back pressure.
- Replace round smoke puffs with wisps that rise, spread, thin, and drift with the weather.
- Validate multiplayer support in play.
- Keep the SP GS-4's firing stock; later versions leave the B&O C-16 entirely stock.
- Use bar on added cab pressure gauges and fix S060/S282 coal-bed visibility.

## 1.4.1 (2026-10-09)

- Introduce multiplayer synchronization for firing actions, boiler systems, and the fire iron.
- Introduce experimental oil-burner support, including flarebacks and flue sanding.
- This testing release predates the GS-4 and C-16 compatibility exclusions in later versions.

## 1.4.0 (2026-10-09)

- Add boiler-water impurities, foaming, carryover, blowdown, and washouts.
- Add fusible plugs and a Hudson low-water alarm.
- Tune firebox behavior and stoker distribution for individual locomotives.
- Sell fire irons in shops beside the shovel.
- Improve floor-lever steps, grate-shaker control, exhaust beats, and firebox-smoke output.
- Fix effects lost during world-origin shifts and effects running on cold boilers.

## 1.3.0 (2026-10-09)

- Add clinker formation, graded grate shaking, and a separate drop-grate lever.
- Add the fire iron for slicing clinker and moving the fire, with a heated-tip glow.
- Add ashpan filling, airflow restriction, cleaning, and glow.
- Show gray ash where the fire has burned down and red embers under ash-covered coal.

## 1.2.0 (2026-10-09)

- Add a continuous coal bed with visible fresh coal, embers, ash, and clinker.
- Add flames and firebox smoke that respond to draft, coal, and exhaust beats.
- Place the exhaust jet at the stack lip and prevent smoke showing through stack walls.

## 1.1.0 (2026-10-09)

- Add mechanical stokers, distribution jets, cab controls, and reversible jams.
- Support the NYC Dreyfuss Hudson, S484-840, and UP FEF-3 No. 844 with realistic firing and stokers.
- Add the Hudson's trailing-truck booster and locomotive-specific feedwater heaters and pumps.
- Add injector priming, temperature effects, automatic restarting, and overflow effects.
- Improve idle smoke, cinders, and smoke/steam sorting.

## 1.0.1 (2026-10-08)

- Start locomotives with a clean burning fire instead of a smothering load of fresh coal.
- Correct the overlay's last-shovelful display after startup.

## 1.0.0 (2026-10-08)

- Initial release with zoned hand-fired coal on the stock S282 and S060.
- Add realistic injectors, aimed shovelfuls, raking, grate shaking, boiler filling, and a fire overlay.
- Add chimney smoke, steam, and cinders that respond to firing and exhaust beats.
