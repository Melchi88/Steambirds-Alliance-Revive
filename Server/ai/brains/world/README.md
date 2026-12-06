# AIs of the open world

Put here the AI files made for units of the open world (`Server\world.json`). The open world gives every unit the generic chase
AI (`generic\generic_chase.json`) until a file here, or an AI chosen for it, replaces it. See `Server\ai\README.md`.

Since 0.13.0 this folder also holds the AIs of 21 world bosses (`<unit>_ai.json`: clockboss, crawler, gargantua, hypnotist, jester, kaiju,
kaiju3B, kraken, notra, pharaoh, phoenix5, raceboss, raijin, raijin3B, solarissun, spiderboss, sprinkles, tank, teslahq, thunderboss and
thunderboss3B). Each one goes through the gun groups its unit data names, one state per group, and fires everything, faster, near the
end of the boss's health. They are reconstructions (the original AI is not in the game files), so a host can choose another AI for any of
those bosses in Server > Open world. An AI whose `units` list names a unit is the open world's default for that unit (when exactly one does).
