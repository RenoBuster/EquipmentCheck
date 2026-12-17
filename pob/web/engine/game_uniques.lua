-- Made by scripts/unique-data.py on 2026-12-17, against Path of Building 0.26.0 (3d6df1a66). Do not edit by hand.
--
-- Unique items the game has and Path of Building does not, and those it still has as they were before patch 1.0.
-- Which uniques exist: poe.ninja, league Conquerors of Wraeclast. Their lines: poe2db.tw. Every line is checked against
-- the modifiers that Path of Building exported from the game. Item data (c) Grinding Gear Games.
--
-- engine/game_data.lua puts them in, and leaves out what the original knows by then.
return {

version = "0.26.0",

-- As the original writes its uniques.
new = {
[[
Abyssus
Goliath Greathelm
Requires Level 58
Implicits: 0
{tags:defences,armour}(200-300)% increased Armour
{tags:critical}(30-40)% increased Critical Hit Chance
{tags:attribute}+(10-20) to all Attributes
{tags:physical_damage,damage,physical}Every Rage also grants 1 to 3 Added Physical Damage to Melee Attacks
{tags:physical}Every Rage also grants 1% increased physical Damage Taken
{tags:resource,life}Every Rage also grants 1 Life gained per enemy killed
Extra gore
]],
[[
Aegis Aurora
Deified Crest Shield
Requires Level 61
Implicits: 1
Grants Skill: Raise Shield
{tags:defences,armour,energy_shield}(200-300)% increased Armour and Energy Shield
{tags:cold_resistance,elemental_resistance,elemental,cold,resistance}+5% to Maximum Cold Resistance
{tags:cold_resistance,elemental_resistance,fire_resistance,lightning_resistance,elemental,fire,cold,lightning,resistance}+(15-25)% to all Elemental Resistances
{tags:block,defences,energy_shield}Recover Energy Shield equal to 2% of Armour over 4 seconds when you Block
]],
[[
Agnar
Vampiric Longsword
Requires Level 9
Implicits: 2
Grants Skill: Level (1-20) Fangs of Agnar
Leeches (8-12)% of Physical Damage as Life
{tags:elemental_damage,damage,elemental,cold,attack}Hits with this Weapon have (2-4) to (5-7) Added Cold Damage per Player Level
{tags:attack,critical}+(5-8)% to Critical Hit Chance
{tags:damage,attack,critical}+(10-20)% to Critical Damage Bonus
{tags:elemental_damage,damage,elemental,cold,attack}Hits with this Weapon Penetrate 50% Cold Resistance against Frozen Enemies
(50-100)% increased Immobilisation Buildup
{tags:elemental,cold}Life Leech recovers based on your Cold damage as well as Physical damage
]],
[[
Ako's Answer
Barrier Quarterstaff
Requires Level 37
Implicits: 1
+(12-18)% to Block chance
{tags:physical_damage,damage,physical,attack}(130-180)% increased Physical Damage
{tags:attack}+(1-3) to Level of all Melee Skills
50% increased Stun Buildup
Strike skills which create Bells are Ancestrally Boosted
Skills which create Bells have +2 to Limit
{tags:ailment}Bells you create are Immune to Elemental Ailments
Hits with this weapon do not count towards the number of Hits Bells take to destroy
]],
[[
Ancestral Arbalest
Piercing Crossbow
Requires Level 50
Implicits: 1
Bolts Pierce 1 additional target
{tags:physical_damage,damage,physical,attack}(75-110)% increased Physical Damage
+(30-50) to Spirit
{tags:resource,life}(25-50)% increased Totem Life
{tags:physical_damage,damage,physical,attack}Hits with this weapon have (1-2) to (3-4) Added Physical Damage per 10 Spirit
100% increased Reservation Efficiency of Totem Skills
Place up to your Totem Limit when placing a Ballista Totem
{tags:damage}Ancestral Bond
]],
[[
Ashcaller
Searing Wand
Requires Level 45
Implicits: 2
Grants Skill: Level (1-20) Burning Effigy
Grants Skill: Level (1-20) Spirit of Ngamahu
{tags:elemental_damage,damage,elemental,fire}Gain 50% of Damage as Extra Fire Damage
(49-59)% more Spell Fire Damage
{tags:elemental,fire}The next (2-3) Fire Spells you cast after gaining a Fire Infusion are Ancestrally Boosted
Ancestral Boost has (15-25)% increased effect on your skills per summoned Spirit of Ngamahu
{tags:elemental,fire}+1 to maximum Fire Infusions
]],
[[
Belmund's Bandolier
Loaded Belt
Requires Level 65
Implicits: 3
Has (1-3) Charm Slot
Grenade Skills have +1 Cooldown Use
Ammunition Skills load (100-150)% increased number of Bolts
{tags:attribute}+(15-25) to Strength and Dexterity
{tags:defences,armour,evasion}+(200-300) to Armour and Evasion Rating
25% chance when you Reload an empty clip for that Crossbow skill to not expend Ammunition for 4 seconds
{tags:attack,speed}(50-75)% increased Crossbow Reload speed
]],
[[
Belmund's Bane
Winged Dagger
Requires Level 61
Implicits: 2
Grants Skill: Level (1-20) Batwing Brume
Projectile Attacks Chain an additional time
{tags:physical_damage,damage,physical,attack}(200-300)% increased Physical Damage
{tags:attack,critical}+(5-7.5)% to Critical Hit Chance
{tags:physical,attack}Hits with this Weapon Impale 5 times
{tags:resource,life}Extracting Impales causes you to recover 1% of Extracted damage as life over 4 seconds
{tags:physical,attack}Targets you have Extracted Impale from cannot ever recover life
]],
[[
Benevolence
Commander Sword
Requires Level 54
Implicits: 3
Grants Skill: Parry
Grants Skill: Level (1-20) Tear Through Reality
Rallies for (10-12)% of Weapon Damage
{tags:attack,critical}+(10-15)% to Critical Hit Chance
{tags:chaos_damage,damage,chaos,attack}Adds (73-157) to (271-367) Chaos damage
{tags:elemental_damage,damage,elemental,fire,ailment}(200-300)% increased Magnitude of Ignite inflicted with this weapon
Chaos Incarnate
]],
[[
Bluetongue
Shortsword
Requires Level 1
Implicits: 1
Grants Skill: Parry
{tags:physical_damage,damage,physical,attack}Adds (6-8) to (10-12) Physical Damage
{tags:attack,critical}+10% to Critical Hit Chance
{tags:attack,speed}10% increased Attack Speed
{tags:resource,mana}Insufficient Mana doesn't prevent your Sword Skills
{tags:resource,mana}100% increased Damage while on Low Mana
]],
[[
Bonemeld
Gold Amulet
Requires Level 45
Implicits: 1
(12-20)% increased Rarity of Items found
{tags:minion,gem}+(1-2) to Level of all Minion Skills
{tags:attribute}+(10-15) to all Attributes
{tags:block}+1% Chance to Block per Undead Minion
{tags:minion}Minions Revive (30-50)% slower
{tags:defences,armour}+50 to Armour per Undead Minion
]],
[[
Caged Mammoth
Titan Mitts
Requires Level 54
Implicits: 0
{tags:defences,armour}(80-110)% increased Armour
{tags:physical_damage,damage,physical,attack}Adds 10 to 15 Physical Damage to Attacks
Aftershocks of Slam skills have (10-20)% chance to create Jagged Ground
(20-30)% increased Glory generation
Melee Skills have (25-75)% reduced Detonation Time
10% Surpassing chance for Slam Skills you use yourself to cause an Aftershock
]],
[[
Cradle of Blood
Anemic Flask
Requires Level 60
Implicits: 0
{tags:flask,resource,mana}No Mana Recovery
{tags:flask}Gains (2-5) Charges when you use a skill per 1% of maximum Life in that Skill's Upfront Cost
{tags:flask}(200-400)% increased maximum Charges
{tags:flask}Requires no charge to use
{tags:flask}Consumes all charges when used to grant Bloodwell for (8-12) seconds
]],
[[
Daresso's Defiance
Gladiator Armour
Requires Level 58
Implicits: 1
Generate 1 Glory when Hit by an Enemy
{tags:defences,armour,evasion}(120-160)% increased Armour and Evasion
{tags:attribute}+(10-20) to Strength and Dexterity
{tags:frenzy_charge}Gain 1 Daresso's Dance whenever you Consume a Frenzy Charge
Lose 1 Daresso's Dance when you take damage from a Hit
{tags:defences}+5% of Armour also applies to Elemental Damage per 5% Chance to Deflect that Hit
]],
[[
Death's Hand
Clasped Sceptre
Requires Level 36
Implicits: 1
Grants Skill: Level (1-20) Heart of Ice
(30-50)% increased Spirit
{tags:resource,life,minion}Minions have (15-30)% reduced maximum Life
{tags:minion}Gain Unholy Might for 10 seconds when your Minions Revive
{tags:minion}Your Minions Gain Unholy Might for 10 seconds when they Revive
{tags:minion,ailment}All Damage dealt by Minions Contributes to Freeze Buildup
{tags:minion}Minions Revive (15-25)% faster
]],
[[
Dreadroar
Bloodstone Amulet
Requires Level 42
Implicits: 2
Grants Skill: Level (1-20) Maul
+(30-40) to maximum Life
{tags:physical_damage,damage,physical,attack}Adds (8-13) to (17-22) Physical Damage to Attacks
{tags:defences,armour}(30-40)% increased Armour
{tags:resource,life}+(60-80) to maximum Life
(30-40)% increased Stun Buildup
{tags:skill}Lose all Rage when you use a Warcry to empower 1 additional Attack per 15 Rage Lost
{tags:resource,life}Recover 1% of maximum Life per maximum Rage over 4 seconds when you Warcry while at maximum Rage
Feral
]],
[[
Dreamer's Benediction
Spiral Wraps
Requires Level 55
Implicits: 1
Grants Skill: Level (1-20) Chayula's Grasp
{tags:defences,evasion,energy_shield}+(40-70) to Evasion Rating
{tags:defences,energy_shield}+(60-100) to maximum Energy Shield
100% increased Attribute Requirements
{tags:caster_speed,caster,speed}(10-15)% increased Cast Speed
{tags:resource,mana,curse}(40-60)% increased Mana Cost Efficiency of Curses
{tags:caster,curse}Curse Skills have (30-50)% increased Skill Effect Duration
]],
[[
Duskblight
Bold Sabatons
Requires Level 61
Implicits: 1
Grants Skill: Level (1-20) Impurity
{tags:speed}(20-25)% increased Movement Speed
{tags:defences,armour,evasion}(120-150)% increased Armour and Evasion
(20-30)% increased Light Radius
+(40-50)% of Armour also applies to Chaos Damage
(40-50)% of Evasion Rating also grants Chaos Damage reduction
]],
[[
Edge of Confluence
Arced Blade
Requires Level 27
Implicits: 0
{tags:physical_damage,damage,physical,attack}(80-120)% increased Physical Damage
{tags:attack,speed}(10-20)% increased Attack Speed
Hits from your Sand Disks inflict 1 Wind Blade
Hits which inflict Wind Blades on Unique targets inflict +1 Wind Blade
Gain Sand-Ingrained after inflicting a total of 50 Wind Blades
]],
[[
Elysium
Sickle Sword
Requires Level 27
Implicits: 3
Grants Skill: Parry
Grants Skill: Level (1-20) Siege of Sands
25% increased Melee Strike Range with this weapon
{tags:physical_damage,damage,physical,attack}Adds (26-32) to (40-48) Physical Damage
{tags:attack}+(200-300) to Accuracy Rating
{tags:attack,speed}(10-15)% increased Attack Speed
(20-30)% increased Area of Effect
Gain Sand-Ingrained after using a Skill from Ready Stance
Breaks (100-150) Armour on Hit
]],
[[
Ervig's Cane
Druidic Staff
Requires Level 11
Implicits: 2
Grants Skill: Level (1-20) Crushing Earth
Grants Skill: Level (1-20) Fungal Terrain
+20 Strength Requirement
(49-61)% more Spell Physical Damage
{tags:caster_speed,caster,speed}(5-10)% increased Cast Speed
(70-100)% increased Stun Buildup
(10-20)% increased Area of Effect
Cannot be Light Stunned while Channeling
{tags:physical}Enemies you Heavy Stun are permanently Crushed
Enemies you Hinder are Dazed
]],
[[
Fellflight
Stellar Amulet
Requires Level 42
Implicits: 2
Grants Skill: Level (1-20) Rend
+(5-7) to all Attributes
{tags:elemental_damage,damage,elemental,fire,attack}Adds (5-8) to (11-15) Fire damage to Attacks
{tags:elemental_damage,damage,elemental,lightning,attack}Adds 1 to (17-21) Lightning damage to Attacks
{tags:elemental,fire,ailment}(30-40)% increased Flammability Magnitude
{tags:elemental,lightning,ailment}(20-30)% increased chance to Shock
{tags:power_charge}Gain a Power Charge every 3 seconds while Sprinting
Gain 2 Rage per second while Sprinting
Feral
]],
[[
Fidelio
Shaded Mask
Requires Level 54
Implicits: 1
Grants Skill: Level (1-20) Curtain Call
{tags:defences,evasion,energy_shield}(100-120)% increased Evasion and Energy Shield
{tags:attribute}+(10-20) to Dexterity and Intelligence
Chance to Deflect Hits is Lucky if Stealth has broken Recently
Surprise enemies in your Presence when you break Stealth
Trigger Curtain Call when your Marks Activate
]],
[[
Grasp of Undeath
Galvanic Wand
Requires Level 25
Implicits: 2
Grants Skill: Level (1-20) Mana Drain
Grants Skill: Level (1-20) Raise Husk
{tags:caster,gem}+2 to Level of all Spell Skills
{tags:caster_speed,caster,speed}15% increased Cast Speed
{tags:resource,life,minion}Minions have 50% reduced maximum Life
{tags:caster,minion}Spells you cast remove 100% of your maximum Life from a nearby
{tags:caster,minion}Minion to deal (40-60)% more Damage
{tags:caster,minion}Trigger Raise Husk if a Minion is killed this way
]],
[[
Greentusk
Sanctuary Sword
Requires Level 10
Implicits: 2
Grants Skill: Parry
Parried Debuff lasts for an additional +1 second
{tags:physical_damage,damage,physical,attack}Adds (8-12) to (14-20) Physical Damage
{tags:attack,speed}(10-15)% increased Attack Speed
{tags:attribute}+(10-20) to Dexterity
Engage applies Parried on Hit while in Off-hand
Hits do not remove the Parried Debuff while in your Main Hand
All Hits count as Consuming the Parried Debuff while in your Main Hand
]],
[[
Hand of Weeping Black
Rattling Sceptre
Requires Level 26
Implicits: 1
Grants Skill: Level (1-20) Skeletal Warrior Minion
Has No Spirit
{tags:physical_damage,damage,physical,attack}Allies in your Presence deal (6-10) to (12-17) added Attack Physical Damage
{tags:minion}Raise Zombie does not Consume a Corpse or Power Charge
{tags:physical_damage,damage,physical}Take Physical Damage equal to 20% of your maximum Life plus maximum Energy Shield when you Raise a Zombie
{tags:minion}Raised Zombies are always empowered
{tags:minion}Raised Zombies have infinite Duration
]],
[[
Hiltless
Arced Blade
Requires Level 27
Implicits: 0
{tags:physical_damage,damage,physical,attack}(90-130)% increased Physical Damage
{tags:attack,speed}(8-12)% increased Attack Speed
You are Blood-Soaked
{tags:physical_damage,damage,physical}Attacks that consume Blood-Soaked deal 3 to 6 Added Physical
{tags:physical_damage,damage,physical}Damage per 10 Blood Loss on you
{tags:physical_damage,damage,physical}Take Physical Damage equal to 8% of your maximum Life when you use an Attack
{tags:physical_damage,damage,physical}Physical damage taken this way causes Blood Loss
]],
[[
Hinekora's Will
Stellar Amulet
Requires Level 44
Implicits: 2
Grants Skill: Level (1-20) Future-Past
+(5-7) to all Attributes
{tags:caster,gem}+1 to Level of all Spell Skills
{tags:resource,life}(20-30)% of Damage taken Recouped as Life
{tags:resource,life,mana}(20-30)% of Damage taken Recouped as Mana
Skills have 33% chance to not expend their Cooldowns when used
33% chance for Recouped Life or Mana to have 1000% increased Recoup Speed
]],
[[
Horns of Brynden
Rusted Greathelm
Requires Level 50
Implicits: 0
{tags:defences,armour}+20 to Armour
{tags:drop}(5-15)% increased Rarity of Items found
{tags:attribute}+(20-30) to Strength
Every Rage also grants 1% increased Armour
{tags:attack}Gain 1 Rage on Melee Hit
]],
[[
Kaom's Roots
Monument Greaves
Requires Level 54
Implicits: 1
Grants Skill: Level (1-20) Mountain's Wake
{tags:resource,life}+(200-350) to maximum Life
Cannot be Knocked Back
Cannot be Light Stunned
Your speed is unaffected by Slows
Gain 1 Crushing Pressure every 0.25 seconds while stationary, up to a maximum of 15
Consume 1 Crushing Pressure to Trigger Mountain's Wake every 0.2 seconds while moving
]],
[[
Makoto
Cursed Blade
Requires Level 65
Implicits: 2
Grants Skill: Level (1-20) Perfect Draw
(10-20)% increased Parried Debuff Magnitude
{tags:physical_damage,damage,physical,attack}(300-350)% increased Physical Damage
{tags:attack,speed}(13-23)% increased Attack Speed
{tags:chaos_damage,damage,chaos}Take 100 Chaos Damage per second per Entropic Wasting while not on Low Life
Gain 1 Entropic Wasting every 1 seconds if you haven't Perfectly Timed a Skill Recently
Lose all Entropic Wasting when you Perfectly Time a Skill
{tags:chaos_damage,damage,chaos}Sword Skills Convert 73% of Physical Damage to Chaos Damage
]],
[[
Molten Tenet
Plate Belt
Requires Level 24
Implicits: 2
Has (1-3) Charm Slot
+(140-180) to Armour
{tags:elemental_damage,physical_damage,damage,physical,elemental,fire}Gain 10% of Physical Damage as Extra Fire Damage
{tags:attribute}+(10-20) to Strength
{tags:elemental_resistance,fire_resistance,elemental,fire,resistance}+(25-50)% to Fire Resistance
{tags:defences,elemental,fire}+(25-50)% of Armour also applies to Fire Damage
{tags:elemental,fire}Enemies in your Presence Gain 10% of their Physical Damage as Extra Fire Damage
{tags:resource,life,elemental,fire}10% of Fire Damage prevented Recouped as Life
]],
[[
Nighthowl
Lunar Amulet
Requires Level 42
Implicits: 2
Grants Skill: Level (1-20) Shred
+(20-30) to maximum Energy Shield
{tags:elemental_damage,damage,elemental,cold,attack}Adds (8-13) to (19-25) Cold damage to Attacks
{tags:resource,life}+(40-60) to maximum Life
{tags:cold_resistance,elemental_resistance,elemental,cold,resistance}+(30-42)% to Cold Resistance
{tags:bleed,ailment}Hits that Freeze targets always inflict Bleeding
{tags:elemental,cold,ailment}Every Rage also Grants 2% increased Freeze Buildup
{tags:speed}10% increased Movement Speed while Sprinting
Feral
]],
[[
Nightwalker
Frayed Shoes
Requires Level 5
Implicits: 1
Grants Skill: Level (1-20) Shadowstep
{tags:speed}10% increased Movement Speed
{tags:defences,evasion}+(20-30) to Evasion Rating
{tags:defences,evasion,energy_shield}+(15-25) to maximum Energy Shield
{tags:damage}(20-30)% increased Damage with Ambushing Skills
{tags:speed}10% increased Movement Speed while in Stealth
]],
[[
Oro's Sacrifice
Twilight Longsword
Requires Level 54
Implicits: 2
Grants Skill: Level (1-20) Infernal Step
Bejewelled
{tags:physical_damage,damage,physical,attack}No Physical Damage
{tags:elemental_damage,damage,elemental,fire,attack}Adds (234-268) to (332-410) Fire Damage
{tags:attack,speed}(14-22)% increased Attack Speed
{tags:elemental,fire,ailment}Hits with this Weapon always Ignite targets that are on Full Life
{tags:elemental_damage,damage,elemental,fire}Gain 12% of Damage as Extra Fire Damage per Sacrificial Flame
{tags:frenzy_charge}Gain 1 Frenzy Charge every 1 second while at maximum Sacrificial Flame
]],
[[
Penance
Conscripted Instrument
Requires Level 65
Implicits: 1
Grants Skill: Level (1-20) Graven Stakes
{tags:physical_damage,damage,physical,attack}(250-300)% increased Physical Damage
{tags:speed}(30-50)% increased Projectile Speed
{tags:attack,speed}(20-30)% reduced Attack Speed
You can apply +(10-15) Maximum Impales on targets
Inactive Ammunition Skills Overload a bolt every second
Enemies killed with this Weapon explode, dealing 1% of their maximum Life as Physical Damage per Impale on them to targets within 2 metres
]],
[[
Pledge of Absolution
Burnished Gauntlets
Requires Level 54
Implicits: 0
{tags:defences,armour,evasion}(80-120)% increased Armour and Evasion
{tags:attack,speed}(8-14)% increased Attack Speed
Gain Deflection Rating equal to 100% of Missing Armour
(80-100)% increased Armour Break Duration
Break your Armour equal to 1% of Physical Damage you deal with Hits
You have Divine Strikes while your Armour is Fully Broken
Hits against you Break Armour equal to (40-60)% of Physical Damage
]],
[[
Redbeak
Shortsword
Requires Level 1
Implicits: 1
Grants Skill: Parry
{tags:physical_damage,damage,physical,attack}Adds (13-16) to (21-24) Physical Damage
{tags:attack,critical}+5% to Critical Hit Chance
{tags:attack,speed}10% increased Attack Speed
You count as on Low Life if you reached Low Life in the past 20 seconds
{tags:damage}100% increased Damage while on Low Life
]],
[[
Reins of the Lord
Scarlet Pendant
Requires Level 60
Implicits: 1
(15-25)% of Skill Mana Costs Converted to Life Costs
{tags:defences,armour}(25-50)% increased Armour
{tags:resource,life}+(175-225) to maximum Life
{tags:bleed,physical_damage,damage,physical,attack,ailment}(20-30)% increased Magnitude of Bleeding you inflict
{tags:bleed,resource,life,physical,ailment}Losing Life causes you to gain that much Corrupted Blood
{tags:resource,life}(25-100)% reduced additional Life Loss from Corrupted Blood
When Corrupted Blood reaches half your maximum Life, remove it to gain Petrified Blood
]],
[[
Riptide
Seaglass Spear
Requires Level 65
Implicits: 3
Grants Skill: Spear Throw
Grants Skill: Level (1-20) Tasalio's Charge
Strikes are Ancestrally Boosted, no more than once every 6 seconds
{tags:elemental_damage,damage,elemental,cold,attack}Adds (118-138) to (212-242) Cold Damage
{tags:elemental,cold,ailment}Gain (15-25)% of Damage as Extra Cold Damage against Frozen targets
{tags:attack,critical}+(5-7)% to Critical Hit Chance
{tags:attribute}+(20-30) to Dexterity
{tags:block,ailment}(200-300)% increased Freeze Buildup inflicted on Parried targets
]],
[[
Sable Edge
Covetous Blade
Requires Level 65
Implicits: 2
Grants Skill: Level (1-20) Feasting Blade
Leeches (15-20)% of Physical Damage as Life
{tags:physical_damage,damage,physical,attack}(250-350)% increased Physical Damage
{tags:attack}+(2-3) to Level of all Melee Skills
{tags:attribute}+(20-30) to Strength and Dexterity
{tags:bleed,physical_damage,damage,physical,attack,ailment}Bleeding you inflict deals damage 100% faster
{tags:attack,speed}25% increased Attack Speed while Leeching
{tags:resource,life}Life Leech effects are not removed when Unreserved Life is Filled
]],
[[
Screamcatcher
Roaring Staff
Requires Level 49
Implicits: 2
Grants Skill: Level (1-20) Unleash
Grants Skill: Level (1-20) Eternal Screams
(83-97)% more Spell Damage
{tags:attribute}+30 to Intelligence
{tags:physical,caster,gem}+3 to Level of all Physical Spell Skills
Debuffs you inflict have (20-30)% increased Slow Magnitude
{tags:elemental_damage,damage,elemental}Deal no Elemental Damage
{tags:physical}Enemies Pinned by you are Pacified
50% increased Pin Buildup
{tags:skill}Trigger Eternal Screams when you Pin a target
]],
[[
Seske's Spoon
Crone Knife
Requires Level 5
Implicits: 0
{tags:physical_damage,damage,physical,attack}Adds (6-9) to (11-16) Physical Damage
{tags:attack,critical}+8% to Critical Hit Chance
{tags:critical}100% increased Critical Hit chance with Ambushing Skills
{tags:physical}Hits Daze enemies that are on full life
{tags:resource,mana,critical}Recover (22-33) Mana when you Kill an Enemy with a Critical Hit
]],
[[
Seven-League Step
Featherweight Boots
Requires Level 1
Implicits: 0
{tags:speed}40% increased Movement Speed
]],
[[
Shattered Moon
Frigid Wand
Requires Level 45
Implicits: 2
Grants Skill: Level (1-20) Arohongui's Bloodmoon
Grants Skill: Level (1-20) Bloodmoon Crystals
{tags:skill}Trigger Blood Moon Crystals on Hitting a Bleeding and Frozen target
(51-63)% more Spell Cold Damage
{tags:bleed,physical,caster,ailment}(25-50)% chance to inflict Bleeding on Critical Hit with Spells
{tags:bleed,physical,elemental,cold,ailment}Cold Damage also Contributes to Bleeding Magnitude
{tags:bleed,physical,elemental,cold,ailment}Aggravate Bleeding on targets you Freeze
]],
[[
Shiversting
Bastard Sword
Requires Level 5
Implicits: 1
Grants Skill: Level (1-20) Arctic Cyclone
{tags:physical_damage,damage,physical,attack}(60-90)% increased Physical Damage
{tags:elemental_damage,damage,elemental,cold,attack}Adds (15-20) to (30-40) Cold Damage
{tags:resource,mana,physical,attack}Leeches (8-10)% of Physical Damage as Mana
{tags:elemental,cold,ailment}50% increased Freeze Buildup
{tags:elemental,cold,ailment}Cannot be Frozen
]],
[[
Siegebreaker
Ornate Belt
Requires Level 50
Implicits: 3
Grants Skill: Level (1-20) Bunkerbuster
Has (1-3) Charm Slot
(10-15)% reduced Charm Charges used
{tags:resource,life}+(60-100) to maximum Life
{tags:attribute}+(20-30) to Strength
{tags:resource,life,minion}Minions have (20-30)% increased maximum Life
{tags:resource,life,minion}Minions Regenerate (1-2)% of maximum Life per second
{tags:minion}-1.5 seconds to Minion Revival timer when you cast Bunkerbuster
]],
[[
Solerai's Radiance
Plate Belt
Requires Level 45
Implicits: 3
Grants Skill: Level (1-20) Blazing Glare
Has (1-3) Charm Slot
+(140-180) to Armour
{tags:elemental_resistance,fire_resistance,elemental,fire,resistance}+(30-50)% to Fire Resistance
(10-20)% increased Light Radius
{tags:elemental_damage,damage,elemental,fire,ailment}Ignites you inflict on Blinded targets deal Damage (80-100)% faster
Targets Blinded by you cannot inflict Damaging Ailments
]],
[[
Sorrowshroud
Ascetic Garb
Requires Level 51
Implicits: 0
{tags:defences,evasion,energy_shield}(180-240)% increased Evasion and Energy Shield
{tags:attribute}+(20-30) to Dexterity
{tags:critical}(30-50)% increased Critical Hit chance with Ambushing Skills
Shades cannot be damaged by enemies while you have no Equipped Helmet
Shade duration is infinite
]],
[[
Spinehail
Penetrating Quiver
Requires Level 55
Implicits: 1
+100% Surpassing chance to Pierce a target
{tags:minion}Minions Revive (60-80)% faster
(40-60)% increased Reservation Efficiency of Minion Skills
Bow Attacks Sacrifice a random Reviving Minion to fire (2-3) additional Arrows
Bow Attacks that Sacrifice a Minion are Pinning
Bow Attacks that Sacrifice a Minion Gain (30-40)% of Damage as Extra Physical Damage
]],
[[
Stalwart Ode
Laminate Buckler
Requires Level 45
Implicits: 1
Grants Skill: Parry
{tags:defences,energy_shield}+(80-120) to maximum Energy Shield
{tags:defences,evasion}(80-120)% increased Evasion Rating
{tags:cold_resistance,elemental_resistance,fire_resistance,lightning_resistance,elemental,fire,cold,lightning,resistance}+(10-15)% to all Elemental Resistances
{tags:defences}Prevent +(5-10)% of Damage from Deflected Hits while you have a Magic Barrier
Gain 1 Magic Barrier when you inflict Parried
]],
[[
The Biting Gale
Full Plate
Requires Level 33
Implicits: 0
{tags:defences,armour}(70-100)% increased Armour
{tags:resource,life}+(60-80) to maximum Life
{tags:cold_resistance,elemental_resistance,fire_resistance,lightning_resistance,elemental,fire,cold,lightning,resistance}+(10-15)% to all Elemental Resistances
Deflect all Hits you take while you have Endurance Charges
-10% to amount of Damage Prevented by Deflection
Lose 1 Endurance Charge when you take Damage from a Deflected Hit
]],
[[
The Celestial Brace
Destroyer Mitts
Requires Level 61
Implicits: 0
{tags:defences,armour}(140-200)% increased Armour
{tags:physical_damage,damage,physical,attack}Adds (12-16) to (24-30) Physical Damage to Attacks
{tags:block}(10-15)% increased Block chance
Gain Fortified when you Block a Hit while your Shield is Raised
Your Armour cannot be Broken
]],
[[
The Flame of Hope
Tribal Bow
Requires Level 50
Implicits: 2
Grants Skill: Level (1-20) Blazing Vortex
Targets can be affected by +1 of your Poisons at the same time
{tags:elemental_damage,damage,elemental,fire,attack}Adds (152-195) to (449-517) Fire Damage
{tags:attack,speed}(13-18)% increased Attack Speed
{tags:elemental,fire,ailment}Ignites inflicted with this Weapon Spread to other
{tags:elemental,fire,ailment}Enemies that stay within 2 metres for 0.5 seconds
Modifiers which make Ignite deal damage faster also affect how quickly it Spreads
{tags:elemental_damage,damage,elemental,fire,ailment}Ignites you inflict deal Damage (50-100)% faster
{tags:elemental_damage,damage,elemental,fire}Avatar of Fire
]],
[[
The Hallowed Monarch
Lavish Crown
Requires Level 54
Implicits: 1
Grants Skill: Level (1-20) Holyflame Link
{tags:defences,armour,energy_shield}(150-200)% increased Armour and Energy Shield
{tags:attribute}+(10-15) to all Attributes
{tags:cold_resistance,elemental_resistance,fire_resistance,lightning_resistance,elemental,fire,cold,lightning,resistance}+(10-15)% to all Elemental Resistances
50% increased Light Radius
On Killing a Rare monster, a random Linked Minion gains its Modifiers for 60 seconds
]],
[[
The Honoured Dead
Closed Helm
Requires Level 45
Implicits: 0
{tags:speed}10% increased Movement Speed
{tags:defences,armour,evasion}(100-150)% increased Armour and Evasion
{tags:resource,life}+(115-155) to maximum Life
{tags:chaos_resistance,chaos,resistance}+(11-17)% to Chaos Resistance
{tags:attack}Targets you Fully Armour Break count as on Full Life
{tags:attack}Critical Hits Break (500-750) Armour
]],
[[
The Leviathan
Chieftain Cuirass
Requires Level 50
Implicits: 0
{tags:defences,armour}(150-300)% increased Armour
+30 to Spirit
{tags:cold_resistance,elemental_resistance,fire_resistance,elemental,fire,cold,resistance}+(35-50)% to Fire and Cold Resistances
Gain 1 Leviathan Scale every 4 seconds
Gain 3 Leviathan Scales for each Endurance Charge you consume
{tags:elemental_resistance,lightning_resistance,elemental,lightning,resistance}You have no Lightning Resistance
]],
[[
The Master's Reach
Tethering Bands
Requires Level 65
Implicits: 1
Grants Skill: Level (1-20) Untether
{tags:defences,armour,energy_shield}(200-300)% increased Armour and Energy Shield
{tags:resource,life}+(75-125) to maximum Life
{tags:attribute}+(15-25) to Intelligence
Reveal Weaknesses against Rare and Unique enemies
Eat a Soul when you Hit an enemy with an Open Weakness
(80-100)% of damage taken from enemies with an Open Weakness Recouped as Life
]],
[[
The Sands of Time
Chronal Sceptre
Requires Level 58
Implicits: 2
Grants Skill: Level (1-20) Transience
Grants Skill: Level (1-20) Suspend in Time
70% reduced Spirit
(4-6)% increased Cast Speed for each different Non-Instant Spell you've Cast Recently
(3-4)% increased Mana Regeneration Rate per 10 Reserved Spirit
10% increased Spell Damage per 10 Unreserved Spirit
{tags:skill}Trigger Suspend in Time on casting a Spell
]],
[[
The Thaumic Draw
Volant Quiver
Requires Level 60
Implicits: 3
Grants Skill: Level (1-20) Archmage
Grants Skill: Level (1-20) Mana Tempest
(20-30)% increased Arrow Speed
{tags:resource,mana}+(150-250) to maximum Mana
{tags:attack,speed}(10-16)% increased Attack Speed
{tags:resource,mana,physical,attack}Leeches (8-10)% of Physical Damage as Mana
{tags:flask,resource,mana}(80-100)% increased Mana Recovery from Flasks
Benefits granted by Archmage also apply to Attacks
{tags:resource,mana,elemental,lightning}Mana Leech recovers based on Lightning Damage as well as Physical Damage
Benefits granted by Mana Tempest also apply to Attacks
]],
[[
The Wanderer
Leather Vest
Requires Level 1
Implicits: 0
+(100-150) to Ailment Threshold
20% increased Experience gain
1% reduced Experience gained per 5 Player levels
{tags:speed}Ignore all Movement Penalties from Armour
You cannot increase the Rarity of Items found
Wayfarer
]],
[[
The Watcher in the Dark
Rotwood Oar
Requires Level 65
Implicits: 2
Grants Skill: Level (1-20) Abyssal Pact
Grants Skill: Level (1-20) Lightless Stalker
+(100-150) to Spirit
{tags:minion,gem}+1 to Level of all Minion Skills
{tags:caster_speed,caster,speed}(10-20)% reduced Cast Speed
{tags:minion_damage,damage,minion}Minions deal (80-120)% increased Damage
{tags:minion_damage,physical_damage,damage,physical,minion}Minions explode on death, dealing (8-12)% of their maximum
{tags:minion_damage,physical_damage,damage,physical,minion}life as Physical Damage to enemies within 2 metres
]],
[[
Torchoak Step
Reefsteel Greaves
Requires Level 45
Implicits: 0
{tags:speed}(15-20)% increased Movement Speed
{tags:defences,armour}(60-80)% increased Armour
{tags:elemental_resistance,fire_resistance,elemental,fire,resistance}+(15-25)% to Fire Resistance
{tags:speed}(20-30)% increased Totem Placement speed
{tags:elemental_damage,damage,elemental,fire}Totems gain Fire Thorns damage equal to (80-100)% of their maximum Life
{tags:elemental_damage,damage,elemental,fire}Your Totems Ignite Enemies within a radius of 2 metres as though dealing Base Fire Damage equal to (160-200)% of their maximum Life
]],
[[
Vile Communion
Lapis Amulet
Requires Level 53
Implicits: 1
+(10-15) to Intelligence
{tags:chaos,caster,gem}+1 to Level of all Chaos Spell Skills
Mana Flasks gain 0.5 charges per Second
{tags:chaos_damage,damage,chaos}When you cast a Spell, set a Mana Flask with greater than 50% of maximum Charges remaining to 50%
{tags:chaos_damage,damage,chaos}That Spell deals 2% more Chaos Damage over Time per Flask Charge removed this way
Consume all Power Charges every 8 seconds to cause Mana Flasks to gain 20 Flask Charges per Power Charge Consumed
]],
[[
Viper's Pledge
Bloodletting Dagger
Requires Level 39
Implicits: 3
Grants Skill: Level (1-20) Blood Sacrifice
Ambushing Hits with this Weapon inflict Corrupted Blood on
Hit equal to (21-37)% of Damage dealt
{tags:physical_damage,damage,physical,attack}(120-140)% increased Physical Damage
{tags:attack,critical}+(3-6)% to Critical Hit Chance
{tags:resource,life}Regenerate 0.33 Life per second per 10 Corrupted Blood removed by your Hits Recently
{tags:aura}(30-60)% increased Presence Area of Effect
{tags:bleed,physical,attack,ailment}50% chance to inflict Bleeding on Hit
{tags:attack}Projectiles from Dagger Skills can Chain from any number of Bleeding targets
]],
[[
Vow of Naoma
Wayfarer Jacket
Requires Level 28
Implicits: 1
Grants Skill: Level (1-20) Dancing Mirages
{tags:defences,evasion,energy_shield}(150-200)% increased Evasion and Energy Shield
{tags:elemental_resistance,lightning_resistance,elemental,lightning,resistance}+(20-30)% to Lightning Resistance
20% less Damage taken if you have not been Hit Recently
{tags:defences,evasion}100% increased Evasion Rating if you have been Hit Recently
]],
[[
Windripper
Greatbow
Requires Level 58
Implicits: 3
Grants Skill: Level (1-20) Perfect Squall
+20% to Maximum Quality
50% reduced Projectile Range
{tags:physical_damage,damage,physical,attack}(80-120)% increased Physical Damage
{tags:elemental_damage,damage,elemental,lightning}Gain (20-30)% of Damage as Extra Lightning Damage
{tags:elemental_damage,damage,elemental,cold}Gain (20-30)% of Damage as Extra Cold Damage
{tags:attack,speed}(12-18)% increased Attack Speed
{tags:elemental_damage,damage,elemental,lightning}Hits with this weapon Penetrate infinite Lightning Resistance of Shocked monsters
{tags:elemental_damage,damage,elemental,cold}Hits with this weapon Penetrate infinite Cold Resistance of Chilled monsters
{tags:ailment}(30-50)% increased Magnitude of Non-Damaging Ailments you inflict
]],
[[
Winter's Bite
Glass Shank
Requires Level 1
Implicits: 0
{tags:physical_damage,damage,physical,attack}No Physical Damage
{tags:elemental_damage,damage,elemental,cold,attack}Adds (8-10) to (15-18) Cold Damage
{tags:elemental,cold,ailment}Hits with this Weapon Impale Frozen Enemies 5 times
{tags:physical,elemental,cold}Treat Cold Damage as though it was Physical for determining Impale Magnitude
{tags:elemental,cold,ailment}Freezes targets with Opening Blows
{tags:elemental,cold,ailment}(40-50)% less Freeze Duration on Enemies
]],
},

-- What has to change in the text of the original: lines taken out, lines put in, another base.
changed = {
	["Alpha's Howl"] = { implicits = { "Grants Skill: Level (1-20) Werewolf Pack" }, add = { "Packleader" } },
	["Apron of Emiran"] = { implicits = { "Grants Skill: Level (1-20) Guillotine" }, cut = { "(40-60)% reduced Duration of Bleeding on You" }, add = { "{tags:resource,life}+(50-60) to maximum Life" } },
	["Atsak's Sight"] = { cut = { "Critical Hits Poison the enemy" }, add = { "Ambushing Hits inflict Poison" }, source = "patch notes 1.0.0c, 16 December 2026 (pathofexile2.com/community/post/12865)" },
	["Beetlebite"] = { base = "Threaded Shoes", was = "Velour Shoes", level = 16, implicits = { "Grants Skill: Level (1-20) Beetle Swarm" }, cut = { "100% increased Thorns damage" }, add = { "{tags:physical_damage,damage,physical,attack}Adds (5-7) to (10-14) Physical Damage to Attacks", "50% chance to Knock Back Bleeding Enemies with Hits" } },
	["Belly of the Beast"] = { add = { "Life Recovery from Flasks can Overflow Maximum Life" } },
	["Birth of Fury"] = { implicits = { "Grants Skill: Level (1-20) Flamewalker" }, cut = { "Drop Ignited Ground while moving, which lasts 8 seconds and Ignites as though dealing Fire Damage equal to 10% of your maximum Life" }, add = { "{tags:defences,armour}+(40-60) to Armour", "{tags:defences,elemental,fire}+25% of Armour also applies to Fire Damage", "{tags:elemental,fire}Flammability cannot be inflicted on you" } },
	["Blood Price"] = { cut = { "(10-15) Life Regeneration per second", "+(100-150) to Stun Threshold", "(30-60)% increased Presence Area of Effect" }, add = { "{tags:resource,life}+(180-220) to maximum Life", "{tags:resource,life,damage}Attacks gain added Physical damage equal to (15-20)% of their Life Cost", "{tags:resource,life,mana}Blood Magic" } },
	["Bloodbarrier"] = { add = { "Deal Physical damage equal to 5% of target's Corrupted Blood when inflicting Parried" } },
	["Blueflame Bracers"] = { implicits = { "Grants Skill: Level (1-20) Frostflame" }, cut = { "+20 to maximum Energy Shield", "+(10-20) to Intelligence" }, add = { "{tags:defences,armour,energy_shield}(120-160)% increased Armour and Energy Shield", "{tags:elemental,fire,ailment}Cold Damage from Hits also Contributes to Flammability and Ignite Magnitudes" } },
	["Bones of Ullr"] = { add = { "{tags:resource,mana}+(20-40) to maximum Mana" } },
	["Briskwrap"] = { cut = { "(40-60)% increased Flask Life Recovery rate", "(40-60)% increased Flask Mana Recovery rate" }, add = { "Consume a Corpse in your Presence every 3 seconds", "25% chance to gain a Frenzy Charge when you Consume a Corpse", "Gain (1-3) Life Flask Charges when you Consume a Corpse", "Gain (1-3) Mana Flask Charges when you Consume a Corpse" } },
	["Bristleboar"] = { cut = { "(3-5) Life Regeneration per second" }, add = { "Every Rage also grants 1 Life Regeneration per second", "+(15-20) to Maximum Rage" } },
	["Byrnabas"] = { implicits = { "Grants Skill: Level (1-20) Storm Caster", "Has (1-3) Charm Slot", "(20-30)% increased Flask Charges gained" }, add = { "{tags:cold_resistance,elemental_resistance,elemental,cold,resistance}+(30-40)% to Cold Resistance", "Cannot be Chilled", "Storm Skills have +1 to Limit" } },
	["Carnage Heart"] = { cut = { "(100-200)% increased amount of Life Leeched" }, add = { "{tags:resource,life,physical,attack}Leech 25% of Physical Attack Damage as Life" } },
	["Corona of the Red Sun"] = { cut = { "+(100-150) to Accuracy Rating" }, add = { "{tags:defences,armour}(40-60)% increased Armour", "{tags:resource,life}Leech (5-15)% of Physical Attack Damage as Life against Ignited Enemies", "{tags:elemental,fire}Life Leech recovers based on your Fire damage as well as Physical damage" } },
	["Coward's Legacy"] = { cut = { "You are considered on Low Life while at 75% of maximum Life or below instead" }, add = { "{tags:speed}5% increased Movement Speed", "{tags:curse}You are Cursed with Despair", "You count as on Low Life" } },
	["Cursecarver"] = { cut = { "(80-100)% increased Spell Damage" }, add = { "(34-44)% more Spell Damage" } },
	["Death's Harp"] = { add = { "{tags:attack}Projectile Attacks with this weapon advance Death's Chords" } },
	["Deathblow"] = { add = { "Gain 1 Reaper's Touch per Power of slain Rare or Unique Enemies" } },
	["Deathrattle"] = { cut = { "(20-40)% increased Spell Damage" }, add = { "(13-16)% more Spell Damage" } },
	["Doedre's Tenure"] = { cut = { "(15-25)% reduced Cast Speed" }, add = { "Spells have +0.1 seconds to Total Cast Time" } },
	["Dusk Vigil"] = { cut = { "(80-120)% increased Spell Damage" }, add = { "(52-59)% more Spell Damage" } },
	["Dustbloom"] = { cut = { "Maximum 10 Fragile Regrowth" }, add = { "{tags:defences,energy_shield}(10-50)% increased Energy Shield Recharge Rate", "{tags:flask,resource,life,mana}(10-50)% increased Life and Mana Recovery from Flasks", "{tags:resource,life,mana}(10-50)% increased Life and Mana Regeneration Rate", "(10-50)% increased speed of Recoup Effects" } },
	["Earthbound"] = { implicits = { "Grants Skill: Level (1-20) Lightning Bolt", "Grants Skill: Level (1-20) Lightning Bolt", "Grants Skill: Level (1-20) Spark" }, cut = { "(80-120)% increased Spell Damage" }, add = { "(51-62)% more Spell Damage", "{tags:skill}Trigger Lightning Bolt Skill on Critical Hit" } },
	["Edyrn's Tusks"] = { cut = { "50% chance to inflict Bleeding", "50% reduced Slowing Potency of Debuffs on You" }, add = { "Cannot be Heavy Stunned while Sprinting", "Possessed by Spirit Of The Boar" } },
	["Effigy of Cruelty"] = { cut = { "(40-50)% increased Spell Damage" }, add = { "(13-18)% more Spell Damage" } },
	["Elevore"] = { cut = { "+(1-2) Charm Slot", "Charms gain 1 charge per Second" }, add = { "{tags:charm,resource,life}+(30-50) to maximum Life per Charm", "{tags:charm,defences}Use a Random Charm when you Deflect a Hit", "{tags:charm}Charms use no Charges" } },
	["Empire's Grasp"] = { cut = { "(10-20)% increased Global Physical Damage" }, add = { "Inflict Sundered Armour on Knocking back enemies with", "Fully Broken Armour" } },
	["Enezun's Charge"] = { cut = { "(80-100)% increased Spell Damage" }, add = { "(36-45)% more Spell Damage" } },
	["Gloomform"] = { implicits = { "Grants Skill: Level (1-20) Shadow Illusion" }, cut = { "You have a Smoke Cloud around you while stationary" }, add = { "Evasion Rating is doubled while Sprinting", "{tags:ailment}Enemies in your Presence are Blinded" } },
	["Guiding Palm of the Eye"] = { add = { "50% reduced Spirit" } },
	["Guiding Palm of the Heart"] = { add = { "50% reduced Spirit" } },
	["Guiding Palm of the Mind"] = { add = { "50% reduced Spirit" } },
	["Hateforge"] = { add = { "+(-10-10) to Maximum Rage" } },
	["Hinekora's Sight"] = { implicits = { "+(5-7) to all Attributes" }, add = { "Inevitable Attack Critical Hits" } },
	["Icefang Orbit"] = { cut = { "(10-20)% chance to Poison on Hit" } },
	["Icetomb"] = { implicits = { "Grants Skill: Level (1-20) Arctic Tomb" }, cut = { "Gain Cold Thorns Damage equal to (10-18)% of your maximum Mana" }, add = { "{tags:defences,armour,energy_shield}(120-160)% increased Armour and Energy Shield", "{tags:resource,mana}+(60-100) to maximum Mana" } },
	["Idle Hands"] = { implicits = { "Grants Skill: Level (1-20) Idle Hands" }, cut = { "(40-60)% increased Evasion Rating", "+(60-100) to Accuracy Rating", "25% increased Attack Speed while on Full Mana" }, add = { "{tags:defences,evasion}+(30-50) to Evasion Rating", "{tags:defences,energy_shield}+(30-50) to maximum Energy Shield", "{tags:resource,mana,speed}12% increased Skill Speed while on Full Mana" } },
	["Igniferis"] = { cut = { "Every 4 seconds, Recover 4 Life for every 0.2 Life Recovery per second from Regeneration" }, add = { "Every 4 seconds, Recover 4 Life for every 0.5 Life Recovery per second from Regeneration" }, source = "patch notes 1.0.0c, 16 December 2026 (pathofexile2.com/community/post/12865)" },
	["Irongrasp"] = { base = "Knight Armour", was = "Vagabond Armour", level = 45 },
	["Keelhaul"] = { implicits = { "Grants Skill: Level (1-20) Geyser", "Has (1-3) Charm Slot", "(30-40)% increased Mana Recovery from Flasks" }, add = { "Trigger Geyser Skill when you use a Flask" } },
	["Keeper of the Arc"] = { cut = { "Alternating every 5 seconds:", "Take 40% less Damage from Hits", "Take 40% less Damage over time" }, add = { "Runic Influx" } },
	["Killjoy"] = { base = "Buckled Wraps", was = "Linen Wraps", level = 45 },
	["Legionstride"] = { add = { "100% increased Block chance while Sprinting", "{tags:speed}20% increased Movement Speed while Sprinting" } },
	["Lifesprig"] = { cut = { "Leeches 1% of maximum Life when you Cast a Spell" }, add = { "Regenerate (5-10) Life per second if you have cast a Spell Recently", "After spending 200 mana your next Plant skill will be Overgrown" } },
	["Liminal Coil"] = { cut = { "(71-113)% increased Spell Damage" }, add = { "(43-53)% more Spell Damage" } },
	["Meginord's Girdle"] = { add = { "Gain (5-30) Rage when any Life Flask effect ends if you have at least 200 Strength", "Skills which require Glory generate 10 Glory every", "second if you have used a Life Flask Recently" } },
	["Midnight Braid"] = { base = "Linen Belt", was = "Rawhide Belt", level = 1, implicits = { "Has (1-3) Charm Slot", "(30-40)% increased Mana Recovery from Flasks" }, add = { "Gain Arcane Surge when you use a Mana Flask" } },
	["Myris Uxor"] = { cut = { "100% increased Culling Strike Threshold" }, add = { "You have Executioner" } },
	["Nebuloch"] = { base = "Execratus Hammer", was = "Brigand Mace", level = 57, implicits = { "Gain 1 Reckoning when Hit by an Enemy" }, cut = { "Damaging Attacks which do not already consume Endurance Charges consume an Endurance Charges if able to Critically Hit" }, add = { "{tags:attack,critical}(40-75)% increased Critical Hit Chance", "Damaging Attacks which do not already consume Endurance Charges consume an Endurance Charges if able to Gain 150% of damage as Chaos damage" } },
	["Nightfall"] = { base = "Glacial Fortress", was = "Fortress Tower Shield", level = 70, implicits = { "Grants Skill: Raise Shield", "Grants Skill: Level (1-20) Soaring Midnight" } },
	["Nightscale"] = { implicits = { "Grants Skill: Level (1-20) Siren's Scales" }, cut = { "Cannot Regenerate Mana if you haven't dealt a Critical Hit Recently" } },
	["Olroth's Resolve"] = { cut = { "Regenerate (2.5-5)% of maximum Runic Ward per second during Effect", "Gain Guard equal to Current Runic Ward for 10 seconds when Effect ends" }, add = { "Lose 50% of current Runic Ward when Effect ends to gain", "200% of that amount as Guard for 10 seconds" } },
	["Original Sin"] = { add = { "{tags:chaos,aura}Chaos Resistance of Enemies in your Presence is 0" } },
	["Powertread"] = { implicits = { "Grants Skill: Level (1-20) Power Leylines" }, cut = { "12% increased Critical Damage Bonus per Power Charge" }, add = { "20% chance when you spawn a Remnant for it to", "be a Power Charge Remnant instead" } },
	["Pragmatism"] = { base = "Maji Platemail", was = "Explorer Armour", level = 65, cut = { "Charms use no Charges" }, add = { "{tags:charm}+(1-3) Charm Slot", "{tags:charm}Charms cannot be Used", "{tags:charm}Grants Wildwood Empowerment Bonuses based on your Charms" } },
	["Prism Guardian"] = { base = "Intricate Crest Shield", was = "Sectarian Crest Shield", level = 65 },
	["Radiant Grief"] = { implicits = { "Grants Skill: Level (1-20) Radiance" }, cut = { "Enemies in your Presence are Ignited as though dealt 200 Base Fire Damage" }, add = { "{tags:resource,life}+(30-50) to maximum Life", "Increases and Reductions to Light Radius also", "apply to Ignite Magnitude" } },
	["Redblade Banner"] = { cut = { "UniqueEnemiesInPresenceMonsterPower1" }, add = { "{tags:aura}Enemies in your Presence have double Power", "Gain Redblade Ferocity for 8 seconds when your Warcry counts at least 20 Power" } },
	["Redflare Conduit"] = { add = { "{tags:defences,evasion,energy_shield}(80-100)% increased Evasion and Energy Shield", "{tags:power_charge}+3 to Maximum Power Charges" } },
	["Sacred Flame"] = { add = { "50% reduced Spirit" } },
	["Sanguine Diviner"] = { cut = { "(80-100)% increased Spell Damage" }, add = { "(35-45)% more Spell Damage" } },
	["Silks of Veneration"] = { base = "Arcane Raiment", was = "Enlightened Robe", level = 67, implicits = { "+1 to maximum number of Elemental Infusions" } },
	["Sire of Shards"] = { cut = { "(80-120)% increased Spell Damage" }, add = { "(50-60)% more Spell Damage" } },
	["Stone of Lazhwar"] = { cut = { "+(15-25)% to Block Chance while holding a Focus" }, add = { "{tags:resource,mana}(20-30)% increased Mana Cost Efficiency", "{tags:block}+5% to Block chance per 10% of maximum Mana you have", "{tags:block,resource,mana}Lose 10% of your maximum Mana when you Block" } },
	["Surefooted Sigil"] = { add = { "Skills which leap into the air grant Agility when you land" } },
	["Taryn's Shiver"] = { cut = { "(80-120)% increased Spell Damage" }, add = { "(53-59)% more Spell Damage" } },
	["The Auspex"] = { cut = { "Raven-Touched" } },
	["The Black Insignia"] = { cut = { "Lose all Tailwind when Hit" } },
	["The Eternal Spark"] = { cut = { "40% increased Mana Regeneration Rate while stationary" }, add = { "100% more Mana Recovery from Flasks" } },
	["The Everlasting Gaze"] = { implicits = { "Grants Skill: Level (1-20) Blessing of Lunaris", "(20-30)% increased Mana Regeneration Rate" }, add = { "{tags:flat_life_regen,resource,life}(4-6) Life Regeneration per second", "{tags:defences,resource,life,energy_shield}Zealot's Oath" } },
	["The Fallen Formation"] = { implicits = { "Grants Skill: Level (1-20) Enduring Legacy", "(15-20)% increased Cooldown Recovery Rate" }, cut = { "+(20-30) to Strength", "+(20-30) to Dexterity", "UniqueMaximumValour1", "UniqueValourAlwaysMaximum1" }, add = { "+60 to Spirit", "{tags:attribute}+(10-20) to Strength and Dexterity", "{tags:resource,life,mana,aura}Allies in your Presence Regenerate Life equal to (2-4)% of your maximum Life per second", "{tags:resource,life,mana,aura}Allies in your Presence Regenerate Mana equal to (2-4)% of your maximum Mana per second" } },
	["The Infinite Pursuit"] = { implicits = { "Grants Skill: Level (1-20) Bonespear Field" }, cut = { "(80-100)% increased Chance to be afflicted by Ailments when Hit", "25% increased Movement Speed while affected by an Ailment" }, add = { "{tags:critical}(10-20)% increased Hazard Critical Hit Chance", "{tags:critical}50% increased Hazard Critical Damage Bonus" } },
	["The Knight-errant"] = { cut = { "(30-50)% increased Armour and Evasion", "+(30-50) to Stun Threshold", "+(30-50) to Ailment Threshold", "Iron Reflexes" }, add = { "{tags:defences,armour,evasion}(60-100)% increased Armour and Evasion", "Gain 1 Valour for every metre travelled", "Alternating every 5 seconds:", "100% increased Armour", "100% increased Evasion Rating", "+(30-50) to Stun and Ailment Threshold" } },
	["The Pandemonius"] = { implicits = { "Grants Skill: Level (1-20) Heart of Ice", "+(10-15) to Intelligence" }, cut = { "Damage Penetrates 75% Cold Resistance" }, add = { "Hits treat Frozen Enemy Monster Elemental Resistance values as inverted" } },
	["The Searing Touch"] = { cut = { "(80-120)% increased Fire Damage" }, add = { "(51-62)% more Spell Fire Damage" } },
	["The Sentry"] = { cut = { "+(30-50) to Accuracy Rating" }, add = { "{tags:elemental,fire,attack,ailment}Ignites you inflict deal Damage 10% faster per Ignite you", "{tags:elemental,fire,attack,ailment}have inflicted Recently, up to a maximum of 200%" } },
	["The Wicked Quill"] = { cut = { "(60-100)% increased Spell Damage" }, add = { "(31-41)% more Spell Damage" } },
	["Thunderstep"] = { implicits = { "Grants Skill: Level (1-20) Thunderous Impact" }, cut = { "+(3-5)% to Maximum Lightning Resistance" }, add = { "{tags:attribute}+(10-15) to Dexterity", "Skills which leap into the air Trigger Thunderous Impact when you land" } },
	["Tidebreaker"] = { implicits = { "Grants Skill: Level (1-20) Anchor Drop" }, add = { "Trigger Anchor Drop Skill when you Heavy Stun Rare and Unique Enemies" } },
	["Titanrot Cataphract"] = { implicits = { "Grants Skill: Level (1-20) Stone Ward" }, add = { "Cannot be Light Stunned" } },
	["Treefingers"] = { add = { "Ignore Strength Requirements of main hand Weapon" } },
	["Umbilicus Immortalis"] = { base = "Rawhide Belt", was = "Linen Belt", level = 24, implicits = { "Has (1-3) Charm Slot", "(30-40)% increased Life Recovery from Flasks" }, cut = { "(30-40)% reduced Flask Effect Duration", "Minions cannot Die while affected by a Life Flask", "(20-30)% increased Flask Charges gained" }, add = { "Life Flasks gain 0.5 charges per Second", "Undead Minions cannot be killed", "Undead Minions deal 5% less damage per 5% of maximum Life they have missing" } },
	["Venopuncture"] = { cut = { "(10-20)% chance to inflict Bleeding" }, add = { "Bleeding Enemies you Kill with Hits Shatter" } },
	["Voll's Protector"] = { add = { "{tags:defences,armour,energy_shield}(150-200)% increased Armour and Energy Shield" } },
	["Windscream"] = { add = { "{tags:curse}Whispers of Doom" } },
	["Xoph's Blood"] = { add = { "(10-20)% of Non-Fire Damage is taken as Fire damage", "{tags:elemental_damage,damage,elemental,fire}Avatar of Fire" } },
	["Zerphi's Serape"] = { base = "Reckoner Jacket", was = "Scalper's Jacket", level = 61, implicits = { "Gain 1 Tailwind when you enter Stealth" }, cut = { "+(40-60) to maximum Mana", "50% increased Attribute Requirements", "(-30-30)% reduced Life Regeneration rate", "(-30-30)% reduced Mana Regeneration Rate" }, add = { "Lose 1% of maximum Life per second while you have a Soul", "Life Regeneration can Overflow Maximum Life", "(0-50)% less Life Regeneration Rate", "(2-4)% increased Life Regeneration rate per Soul" } },
},

}
