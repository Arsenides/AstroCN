Extract the zips into the Melvor Idle 2 game folder (next to the game's program): the loader first, then any mods. `AstrolabeAll` has everything. Linux and Steam Deck: the `-Linux-` zips for the native game, the Windows zips under Proton; mod zips are the same on both. Mac with Apple Silicon: don't extract the zips; close the game and paste `curl -fsSL https://raw.githubusercontent.com/Arsenides/AstroCN/main/Install-Release.sh | bash` into Terminal, which installs the `-Mac-` zips. Close the game first when updating; your settings are kept.

Already using Melvor Mod Loader? Keep it and extract only the mod zips you want. Astrolabe mods now run on either loader. Update all Astrolabe mods together with this release.

## 0.5.17.1
跟进上游 0.5.16 与 0.5.17，并把新增界面文本完整汉化。把 zip 解压到 Melvor Idle 2 游戏目录即可，安装方式与上游相同；先关游戏。

- 新增内容汉化：航线 0.17.0 的多目标（+ 或）、条件（+ 仅当）、新目标（剩余数量、金币、其他货币）、材料新选项「使用仓库中现有的，用完再采集更多」、分组默认折叠与拖拽落点预览、「停止步骤」按钮、Shift+点击队列按钮快速添加、分享代码 CRS2:；航线 0.16.7 的次数统计修正；货舱 0.7.6 的「不在仓库」标签页与「清除所有规则」；望远镜 0.5.7 的面板层级修正；加载器 0.5.16。
- 版本号：0.5.17.1（上游 0.5.17 + 汉化修订 1）；航线 0.17.0.1、货舱 0.7.6.1、望远镜 0.5.7.1。

## 0.5.17
- Course 0.17.0: a step can have several goals. Press "+ or" in Add a step: "until Fishing level 40, or 500 shrimp, or 2 hours", and the first one reached ends it.
- Course 0.17.0: a step can have conditions. Press "+ only if": a skill's level, how many of an item the bank has, one item against another, or a currency. When they don't hold as the step's turn comes, it is skipped or waits, as you choose.
- Course 0.17.0: new goals for any action: only this many of an item are left, GP, and other currencies such as Slayer Coins and Prayer Points.
- Course 0.17.0: codes for queues that use any of these (or of the new Materials choice below) start with CRS2 and only load in Course 0.17 or newer; an older version says "That is not a Course code". Codes for all other queues work everywhere as before.
- Course 0.17.0: a new Materials choice for Fastest XP, Most GP and Mastery steps: "Use what's in the bank, then gather more". The step uses your ingredients first and gathers more when they run out, instead of stopping (thanks jonbarksdale, #15).
- Course 0.17.0: Mastery steps that gather count the gathering when they pick a task and in the time to the rank, and gather only what the task still needs. On the Mastery tab, pick the materials beside Queue to next rank; it now gathers more when the bank runs out unless you pick otherwise.
- Course 0.17.0: for Fastest XP and Most GP steps that gather, the Whole queue time counts the gathering, and a round of gathering is no bigger than the level or time left needs. The new Materials choice also counts what your other bank stock can be made into (ore for bars) when it picks an action.
- Course 0.17.0: Mastery tasks that ask you to preserve or spend an item are done with a recipe that uses it. Before, Course made the item instead, which never counted.
- Course 0.17.0: going back to an older Course after using a new goal or Materials choice gives that character an empty queue and default options there (the old file is kept, ending in .json.bad). From this version on, only the steps a version can't read are left out.
- Course 0.17.0: steps that gather for themselves gather in time for the next whole recipe or Herblore batch, instead of waiting or dipping into the stock they keep aside; a plan no longer spends an ingredient on making another one it needs (bars for a shield's spikes); and hunts without a trap in the bank are timed at your own speed (#15).
- Course 0.17.0: an alert when thieving or agility has no food left that it may eat. Before, it went on without a word until you were knocked out.
- Course 0.17.0: a Stop step button (left of Pause) ends the step the queue is on and moves on to the next. Right-click the step to stop it and take it off the list.
- Course 0.17.0: Shift+click the Queue button on a skill or combat page to add that page's action straight away, with the goal of the last step you added.
- Course 0.17.0: a skipped step still says so after Undo or a restart, instead of "done".
- Course 0.17.0: thieving and agility no longer stay on bonus food (sushi, soup) that has run out. The next bonus food goes on right away, or healing food when there is none (thanks Mitch).
- Course 0.17.0: a fight step ends when you run out of runes, or of ammo with "Put on more ammo" off. Before, the fight went on without attacking.
- Course 0.17.0: changing a running step's goal to "gain N more" counts from that moment, not from an empty bank, and pausing while a step waits to begin can be resumed where it was.
- Course 0.17.0: switching characters without closing the game no longer ranks the new character's actions by the last one's rates, also during time away (thanks jonbarksdale, #16). Mastery Guild tasks to gain an item find their action after a switch too (#17).
- Course 0.17.0: Mastery steps that gather can start from an empty bank. "Reach level N" and "N GP worth of items" tasks were left for you when the bank had no ingredients for the skill.
- Course 0.17.0: Fastest XP and Most GP on "Use what's in the bank" no longer put an action first when the bank has some of its ingredients but not enough to make one.

## 0.5.16
- Course 0.16.7: a Times goal counts what the game counts: caught animals (not every trap), finished thieving targets (not every attempt), finished agility courses or arenas; its time estimate goes per tree felled, rock broken or target finished, and so do Mastery Guild task estimates (thanks jonbarksdale, #13).
- Course 0.16.7: plans start with a whole recipe for the first craft (5 leather for a cowl, though preservation makes the average 4), plan Herblore in whole batches, rate a hunt with the trap its step will use, and treat a hunt's bait as a supply like Fishing's (#13).
- Hold 0.7.6: rules for items you don't have right now show in the Bank table (under a Not in bank tab button), so you can change or remove them, and Clear all rules removes every keep and junk rule (shop rules stay). Before, a rule was only reachable while you had the item.
- Course 0.16.7: step groups start folded, so a long plan takes one line until you open it. Click a group's heading (or its arrow) to show or fold its steps; when the queue reaches a group, it opens so you can see the running step (thanks luosky, #14). Dragging steps is easier to aim: a line by the pointer says where they'll go (into a group, out of it, before a step), a group they'd join lights up, and they can be dropped at the very end of the list. Hold a step on a folded group for a second to open it, the list scrolls when you drag near its edge, and right-click a step for Move into a group.
- Spyglass 0.5.7: the XP/h labels on skill cards no longer show through the game's menu and popups.

## 0.5.15
- Course 0.16.6: healing in fights no longer eats after every hit. Eating by hand restarts your attack, so Course now eats only when one of the monster's biggest hits could knock you out before the game's auto-eat (never above half HP), or, if you pick it, only below an HP % you set (Options > Food: Heal in fights, Eat).

## 0.5.14
Course: combat
- Course 0.16.5: light for dark areas (Options, on at first). Before a fight in a dark area, Course puts on light you own until the darkness is matched, and no more: light that never runs out in a free slot first (Miner's Helmet, Glowstone Ring, Will-o'-Wisp Lantern), then jars and lit lanterns (cheapest per fight first), then glowing food, then the Radiance prayer, then swapping gear (never an offhand next to a two-handed weapon). Set bonuses count, so the Dawnsteel piece that completes the set brings the set's light too. What it swapped goes back after. It checks again during the fight, and History and an alert say when you can't reach the darkness or will soon run out. Each step can tick light items to always use together (with automatic light for the rest, or only those), or use none.
- Course 0.16.5: prayers for combat steps: the loadout's own, the best for the fight, or none. Best asks Astrolabe Chart to try every prayer you have unlocked against the monster and keeps the ones that help most; without Chart it takes the strongest prayer for your combat style plus the strongest general one. Your own prayers go back when the queue ends.
- Course 0.16.5: prayer points are kept up from bones in the bank (Options, on at first): the cheapest per point by sell value first, never a locked stack or bones a queued step needs. With no points or bones left the prayers go off, and back on when bones turn up; History and an alert say when your points and bones won't last an hour.
- Course 0.16.5: new "Bury bones for prayer points" step (after Open from bank): buries one kind of bone, or any, until you have the points you set; skipped with an alert when the bones fall short.
- Course 0.16.5: healing in fights (Options, on at first). The game only auto-eats at its auto-eat point, so a hard hitter could knock you out between eats. Course eats your food up to near full as soon as two of the monster's biggest hits could take you to that point, in any fight, queued or not. An optional HP floor makes it heal earlier.
- Course 0.16.5: food in fights works like thieving: the fight's bonus food (glowing food, damage food) stays on and Course heals with your plain food. Each combat step picks its food: as it is, the biggest heal, the cheapest per HP, or the best for the fight (asks Chart). With Chart installed, a step warns when your food won't last an hour; any step warns when the monster can knock you out from full HP or with two hits in a row. All food settings are on a new Options > Food page, shared by fights, thieving and agility.
- Course 0.16.5: pausing the queue on a combat step pauses the fight, and Resume unpauses it; pausing or unpausing the fight in the game does the same to the queue.

Course: everything else
- Course 0.16.5: the planner uses your own rates, read from the game, for Woodcutting, Mining, Fishing, Thieving, Agility, Hunting and Astrology too, the same numbers Spyglass shows.
- Course 0.16.5: share codes keep each step's loadout (found by name in someone else's game), weapon, stance, toolbelt set, prayers, food and light, and saving a pasted code as a new queue keeps whether it loops.
- Course 0.16.5: no more short freeze every 30 seconds while a queue runs (the Mastery Guild equip check).
- Course 0.16.5: no longer empties the food slot when you start thieving or agility with only food Options save for combat (#10). It keeps your food selected and says so in History.
- Course 0.16.5: Course has its own tests now, for goal text, counting and share codes (thanks jonbarksdale, #12).

Spyglass
- Spyglass 0.5.6: recipe rates cover the gathering skills: every tree, rock, fishing spot, thieving target, agility path, hunting animal and constellation gets its XP, gold or profit per hour, and hovering its XP shows the whole hour. Per hit for Woodcutting and Mining, per cast for Fishing (bait used included), per attempt for Thieving, per lap for Agility, per catch for Hunting and per study for Astrology. Thieving and Agility show the HP you lose and the food that eats, and the panel says how long your bait or food lasts.
- Spyglass 0.5.6: the hour panel also shows when you hover the XP in the panel on the right (the recipe you picked or are making, or the tree, rock or spot you're on).
- Spyglass 0.5.6: each skill's cards show the rate in one fixed place next to the XP tag, and it's in place right after a tab switch.

Chart
- Chart 0.1.3: other mods can ask Chart for the best prayers and the best food for a fight, and how much food a fight eats (Course uses all three). Best setup can also try your glowing foods (Try: Food), and the fight details show a dark area's darkness and the light you have.

Loader and wiki
- Loader 0.5.14: Uninstall.cmd stops while the game is running, as Install.cmd does (Mac: pull request #11 by jonbarksdale).
- Loader 0.5.14: a late frame is written to AstrolabeLoader.log with what each mod took, to find the cause of lag.
- Wiki planner: a plan with a part it can't time (a monster drop) says so instead of "< 1 min".
- Wiki: with a save loaded on the public wiki, item and monster pages no longer sit at "Working out your best ways..." for ever; they point to Astrolabe Tools for those panels.

## 0.5.13
- Spyglass 0.5.5: recipe rates (turn on under Spyglass's item list). Every recipe card of Smithing, Crafting, Fletching, Runecrafting, Beastcrafting, Cooking, Herblore and Firemaking shows its XP, gold or profit per hour, whichever you pick; the best one you can make is in gold. Hover the card's XP for the whole hour: XP, what it makes and uses, what that sells for, the profit over selling the ingredients, how long one takes, and how long your bank lasts. Your gear, upgrades and mastery count.
- Course 0.16.4: the planner also uses your own rates for Herblore and Firemaking, the same numbers Spyglass shows.
- Course 0.16.4: Plan an item says why it can't make something whose only recipe is still locked ("only Herblore Potion P2-A makes this, and it isn't open for you yet: it needs ..."), instead of just "bring it yourself".
- Hold 0.7.5, Course 0.16.4: the game no longer slows down over a long session with Hold open or selling by rules. Reading sale prices left a piece behind in the game each time.
- Course 0.16.4: queues can't be lost if the game crashes while saving one. A queue file that can't be read is kept as `.bad` instead of being written over.
- Course 0.16.4: loading a saved queue keeps Plan an item's Avoid ticks.
- Course 0.16.4: share codes keep a step's funding (gathers its own ingredients, or uses nothing from the bank), whether Most GP sells what it makes, and the skill's other mode (Sacrificial Anvil, Astral Offerings). A code with a bad step loads the rest and says which step it skipped. A code from Astrolabe Tools that can't be read is kept in the inbox as `.bad`.
- Course 0.16.4: a step that keeps killing you stops. After 3 deaths on one step (combat, thieving or agility) Course skips it, or pauses the queue; Options set the number and which. Each death is noted in History with what it cost.
- Course 0.16.4: a dungeon step "until it stops by itself" ends after the run, instead of running the dungeon forever.
- Course 0.16.4: editing a step keeps its progress: "30 runs" at 20 changed to 40 carries on from 20. A finished step stays finished.
- Course 0.16.4: ticks, the selected step and the step you're editing stay on the same steps while the queue runs. Before, Remove could take off the wrong steps after the queue took finished ones off or put food or refill steps in.
- Chart 0.1.2: "better by more than luck" is stricter when a fight ended early with only a few slices, so an upgrade isn't called on too little fighting.
- Chart 0.1.2: Best setup searches are faster: your best so far is fought once per round instead of once per slot, and slots already checked against it aren't raced again.
- Chart 0.1.2: Best setup only changes a slot when the new choice is clearly better than what you had; a change that's only as good (within luck) is put back and listed under close calls.
- Chart 0.1.2: what's in your toolbelt counts as yours in Best setup (a charm or potion with none left in the bank), and when every change is put back the Best line shows your own numbers.
- Chart 0.1.2: a pet unlocking during a simulated fight no longer makes every later fight load a fresh copy of you (the copy never unlocks pets now), which slowed long searches a lot.
- Course 0.16.4: after switching characters, Add a step shows the new character's skills and locks (it kept the first one's until the game restarted).
- Course 0.16.4: a looping queue whose steps are all already done waits a minute before starting over, instead of starting over twice a second.
- Course 0.16.4: Plan an item no longer leaves out a step when it can't find a way to train for its level; the step goes in and says what it needs.
- Course 0.16.4: Undo after loading a saved queue also puts back "take finished steps off" and the queue to load next.
- Loader 0.5.13: a failed update check (no internet, GitHub down) tries again an hour later instead of the next day.
- Loader 0.5.13: Mac: keys with Cmd can be bound (they used to lose the Cmd), and the bug report says Cmd+V. A key bound with the Windows key no longer fires without it.
- Loader 0.5.13: the Mods menu warns when a window's key is the same as the Mods menu's own key.
- Course 0.16.4, Chart 0.1.2: search lists (pick an action, an item, a monster) open under their button when a window's size isn't 100%.
- Course 0.16.4, Logbook 0.4.5: the small Course and Logbook panels follow the Mods menu's window size, and stay in the same corner of the screen when the window size or the game's UI Scale changes (they kept their size and pixel spot, so they drifted). Your current spot carries over.
- Beacon 0.5.6: alert notes follow the Mods menu's window size too.
- Beacon 0.5.6: after time away, the levels, Mastery Guild ranks, pets and new items you gained come as one "while you were away" alert (and one Discord post) instead of one alert each. It has its own row under Skills and drops.
- Beacon 0.5.6: Mastery Guild rank posts on Discord get their own title and colour.
- Astrolabe Tools: only answers to its own address (127.0.0.1 or localhost), so a web page can't read your save through it.
- Course 0.16.4: the Slayer tab no longer rebuilds itself every 2 seconds, so tooltips and the selection stay put.
- Course 0.16.4: switching skill or set in Toolbelts with unsaved changes asks first (pick again to drop them) instead of dropping them.
- Course 0.16.4: Most GP prices by what the game would pay you now, sell-price bonuses included.
- Course 0.16.4: after Astrolabe Tools closes, the planner goes back to the base rates instead of keeping Tools' rates labelled as yours.
- Course 0.16.4: Mastery fishing estimates count your own priority fish when Course isn't picking them.
- Course 0.16.4: the queue panel, Saved tab, History tab and Plan an item do much less work while the queue runs.
- Logbook 0.4.5: nothing from the game's catch-up on time away slips into the live session's rates.
- Anchor 0.3.4: backups can't vanish from the list. If its list file breaks or misses some, Anchor finds the backup files and lists them again ("found on disk").

## 0.5.12
- Course 0.16.3: a dungeon step's "times" goal counts finished runs, not kills: "Harvest Farm, 30 runs" no longer stops after about 7 runs (thanks jonbarksdale, #8).
- Course 0.16.3: "times" steps show time left from their own pace once they've run a minute, kills and dungeon runs included.
- Mac: the install signs Melvor2.app again on your Mac, so game 0.11.9 opens instead of being called damaged. Paste the install line again after every game update (thanks jonbarksdale, #9).

## 0.5.11
Works with game 0.11.9, and needs it: update the game first. With Loader 0.5.10 the game closes at start on 0.11.9.
- Loader 0.5.11: starts the game again after its move to a new engine version (Godot 4.8).
- Anchor 0.3.3, Beacon 0.5.5, Chart 0.1.1, Course 0.16.2, Deckhand 0.3.4, Hold 0.7.4, Spyglass 0.5.4: number boxes with words around them ("keep 100", "5 min") use the game's new way of showing them.
- Chart 0.1.1: no more "could not be cut off from the game's music" line in the log.

## 0.5.10
- Course 0.16.1: the planner uses your own rates for Smithing, Crafting, Fletching, Runecrafting, Beastcrafting and Cooking, read from the game (gear, upgrades, mastery and the rest), without Astrolabe Tools.
- Course 0.16.1: "until a skill reaches" takes any level you type: typing 20 no longer turns the 2 into your next level.
- Loader 0.5.10: Mac (Apple Silicon) zips and a one-line Terminal install (thanks jonbarksdale, #6).
- Loader 0.5.10: Astrolabe's old Action Queue (now Course) is no longer loaded, so Course can move its saved queues over; Install.cmd keeps its DLL for that and leaves falorfrozen's Action Queue alone (#7).

## 0.5.9
- Chart 0.1.0 (new, F2): a combat simulator using the game's own combat on a hidden copy of you. Ranks every fight per hour with 95% ranges (slayer tasks too), compares setups on the same dice, and finds the best gear, prayers, potions and spell for a fight or a drop, the best of what you own, and the items and upgrades worth getting.
- Course 0.16.0: equip tasks keep the item on when Chart finds it's an upgrade for the fight you're in.
- Course 0.16.0: Mastery Guild steps: work through a skill's guild tasks, quickest points first, until a rank ("Fishing until Skilled Angler").
- Course 0.16.0: fishing for guild tasks picks the priority fish and bait that help each task (yours go back after).
- Course 0.16.0: equip tasks done for you: the item goes on for a moment, your gear goes straight back.
- Course 0.16.0: Mastery tab: every guild's rank, the next one, time to it, and queue to it in one click.
- Course 0.16.0: Hunting picks trapless or the best trap, bait for guild tasks that need it, and times every hunting guild task.
- Course 0.16.0: "times" goals count felled trees, mined ores and finished smithed or crafted items, not each swing or strike (#4).
- Course 0.16.0: chain saved queues (load and start another when one ends), and per-queue "take finished steps off".
- Course 0.16.0: optional: the game follows the queue to each skill's page.
- Course 0.16.0: Plan an item can avoid Thieving, Combat drops, Shops or Chests (cook the Apple Pie, don't thieve it).
- Course 0.16.0: right-click a making step and pick "Make what it needs first" to plan the missing ingredients before it.
- Course 0.16.0: "time passes" takes hours and minutes.
- Course 0.16.0: hunting steps can run until the animal's journal reaches a level.
- Course 0.16.0: toolbelt sets top a consumable up to its refill amount and leave the rest in the bank (thanks luosky, #5).
- Beacon 0.5.4: Mastery Guild rank-up alert.
- Spyglass 0.5.3: item tooltips show the guild tasks the item counts toward.

## 0.5.8
- Course 0.15.1: name a group when you make one, and rename any group (right-click).
- Course 0.15.1: drag a step into or out of a group, or right-click it to put it in the group next to it; Up and Down reorder inside a group.
- Course 0.15.1: adding the same saved queue or code twice makes two separate groups.
- Thanks to luosky for the idea (loader #3).

## 0.5.7
- Course 0.15.0: Pause keeps your place: Resume carries on with the same step, count and timer kept.
- Course 0.15.0: fixed "done N times" steps showing a negative count after a restart or the title screen.
- Course 0.15.0: Astrology steps can stop at an amount of knowledge, or when the next minor node can be unlocked.
- Course 0.15.0: agility course steps can stop when the technique the course trains reaches a level.
- Course 0.15.0: combat switches to other food from the bank when the fight's food runs out, and puts on more arrows or bolts when they run out.
- Course 0.15.0: toolbelt sets can take an item off a slot (the stealth potion for easy targets).
- Loader 0.5.7: a Support on Ko-fi button at the bottom of the Mods menu (F1).

## 0.5.6
Works with game 0.11.8.
- Logbook 0.4.4: the Welcome Back summary scrolls side to side when it doesn't fit, no need to lower your UI scale.
- Spyglass 0.5.2: the tooltip panel stays clear of the game's new "Hold Shift" line.
- Course 0.14.7: turns on a waiting rare event bonus (Aurora) when a step trains its skill.

## 0.5.5
- Course 0.14.6, Hold 0.7.3, Logbook 0.4.3, Spyglass 0.5.1, Beacon 0.5.3: bank stacks with Placeholder ticked count again (Course's thieving and agility food, Hold's Open all and Bury all, and more skipped them).
- Course 0.14.6: Mage Tower targets work: the Fire Wizard Hat and Robes go on from the bank (after the step's set), instead of the targets showing as locked and steps being skipped. Locked actions say what they need.
- Course 0.14.6: the whole queue's time left and when it should be done.
- Course 0.14.6: right-click to make ticked steps a group, or take one step out of its group.
- Logbook 0.4.3: rare drops go by the game's own drop odds (1 in 200 or rarer, or a thieving target's rare loot), so common loot no longer shows up as rare. Chests and nests you open count too, by the game's own rarity colors.
- Logbook 0.4.3: a Luck tab: rare drops you got against what the odds expect, and dry streaks.
- Spyglass 0.5.1: the tooltip panel no longer stretches when Shift shows gear stats, and no longer lags behind the tooltip. Chances show in the game's rarity colors.
- Anchor 0.3.2: backs up before a game update and before Hold sells by hand. Restore says what you'd lose before you confirm, and Logbook starts a fresh session from the restored save.
- Hold 0.7.3: shop items a skill makes can be planned in Course instead of bought.
- Wiki and Spyglass: drop chances are per action (a Craftsman's Molten Glass is 1.5%, not 10%).

## 0.5.4
- Course 0.14.5: a new Open from bank step opens chests, packs and clumps (down to an amount you keep). Plan an item uses them: Seaweed plans fishing Seaweed Clumps, then opening them.
- Course 0.14.5: Fastest XP from the bank picks only what the bank can feed. Gathering its own ingredients opens chests and clumps, and Fastest XP buys what no skill makes (Sushi Base), so it can level through sushi from an empty bank.
- Course 0.14.5: default toolbelt sets per skill, put on by every step of that skill without its own set.
- Course 0.14.5: a Buy from shop step you can't buy from yet makes the item instead when a skill can (Sushi Base before Skilled Chef).
- Loader 0.5.4, Course 0.14.5, Beacon 0.5.2, Deckhand 0.3.3, Hold 0.7.2, Logbook 0.4.2: unticked check boxes are easy to see.

## 0.5.3
- Spyglass 0.5.0: the tooltip panel matches the game's tooltip, with skill icons, what you can do now first and its rate per hour (with Course), locked ways dimmed with what they need, and a choice of always, while holding Shift, or never. Shift+F10 over an item plans it in Course.
- Course 0.14.4: training a skill you can't train yet plans what opens it first (Astrology's first constellation needs Woodcutting 8 or Farming 6; the plan trains the quicker one). It waited on "nothing to train yet".

## 0.5.2
- Course 0.14.3: no longer starts actions you haven't unlocked. A step checks the game's requirements first and stops, saying what it needs, if something is still locked. Please update.
- Course 0.14.3: planning a locked item plans its unlock: levels, Astrology training, and studying the constellation until you observe the place.
- Course 0.14.3: Add a step adds what opens a locked action with it, or explains why it can't. Planning goes through locked ingredients too (Moonlight Minnow: train Cooking, open Moonlit Stream, fish, cook).
- Course 0.14.3: planned steps and unlock steps stay together as a foldable group that moves as one.
- Spyglass 0.4.0: hover an item anywhere and press F10 to look it up; item tooltips show how to get the item (can be turned off). Thanks to luosky for the idea.
- Deckhand 0.3.2: the mill only switches to unlocked products.

## 0.5.1
- Loader 0.5.1: Preview in Report a bug shows the whole report before you copy it.
- All mods (Anchor 0.3.1, Beacon 0.5.1, Course 0.14.2, Deckhand 0.3.1, Hold 0.7.1, Logbook 0.4.1, Spyglass 0.3.1): windows no longer grow for nothing when a list refreshes, and shrink back when you hide Preview or Help.

## 0.5.0
A look over every mod's window, like Course got in 0.4.5, and Linux support.
- Linux and Steam Deck: new `AstrolabeLoader-Linux` and `AstrolabeAll-Linux` zips for the native game.
- All mods: tabbed windows size to each tab; drag the corner to keep a size per tab, double-click it to fit again.
- Hold 0.7.0: bank tabs show your own tab names, Cleanup groups fold, Shop columns fit, History by day with a filter, and a tour per tab.
- Beacon 0.5.0: four sections (Alerts, Sound, Discord, Recent), grouped alerts, readable sound names you can hear on hover.
- Logbook 0.4.0: a Net column, tables that fit, rare drops only by default, past sessions by day with the newest open.
- Anchor 0.3.0: what changed since the backup before, backups by day, notes edited in place.
- Spyglass 0.3.0: recipes show what they take, columns fit, a filter for what's in your bank.
- Deckhand 0.3.0: tidier settings, green or yellow status per section, the log by day.
- Course 0.14.1 and Loader 0.5.0: small fixes; the Mods menu says what each mod is for.

## 0.4.5
- Course 0.14.0: Sacrificial Anvil and Astral Offerings. Steps that don't count items can use them (tick "Mode"); Course turns them on for the step and back after. Most GP uses the anvil by itself (about 5% more GP than selling); Fastest XP when ticked.
- Course 0.14.0: thieving and agility food has its own Options section: eats the cheapest per HP first (or the biggest heal), a food table with heals, counts, GP per HP and bonuses, combat food saved for combat unless ticked, and what happens when a step runs out of healing food (keep going, next step, make more and come back, or idle until there's food). Make more can leave your bank stock alone and previews what it will make.
- Course 0.14.0: Options are split into four sections: Queue, Gear and combat, Thieving and agility, Display.
- Course 0.14.0: Saved and shared shows whether your queue changed since you saved it, lists saved queues with their steps, and previews a pasted share code before adding it (or replacing your queue, or saving it as new). Rename, Add to my queue, and undoable Load.
- Course 0.14.0: Add a step and Plan an item tidied up: Add step at the bottom, steps can go after the selected one or at the top, and Plan can gather every ingredient so your bank stock stays.
- Course 0.14.0: right-click a step for Edit, Duplicate, Move and Remove. Toolbelts show what's on now, Slayer groups its rules, History folds by day, highlights what needs a look until you've seen it (you pick what counts), can show only those lines, clears by age, and keeps a set number of lines.
- Course 0.14.0: the Tour button has a walk through each tab.
- Course 0.14.0: thieving and agility no longer eat the sushi as plain food: the food check now also runs while the game catches up on time away, heals a little earlier, and never heals with bonus food. With no plain food in the bank it tells you once.

## 0.4.4
- Course 0.13.0: Most GP and Fastest XP can now use only actions that need nothing from the bank, or gather their own ingredients first (self-funded, ranked by GP or XP per hour of your own time, and your existing stock is left alone). Pick it under "materials" when adding the step. Add a step also shows the top five picks right now, with their GP or XP per hour.

## 0.4.3 fixes
- Course 0.12.2: the planner data now downloads without Astrolabe Tools running. Before, Most GP, Fastest XP and Plan an item waited on "planner data not loaded" for most players. Steps above a "Run from here" no longer show as "done".

## 0.4.2 fixes
- Logbook 0.3.3: farm harvests, ranching, the grain mill, opened items and shop buys no longer show up as rare drops.

## 0.4.1 fixes
- Course 0.12.1: steps whose goal was already met show "already met" instead of a red "skipped"; clearer Agility best-path names.
- Hold 0.6.1 and Logbook 0.3.2: small wording fixes ("1 rule"; "idle" instead of 0 XP per hour).

## Course 0.12.0
- Runs while the game is closed: when the game catches up on time away, steps that reach their goal move on to the next. History shows when each happened; alerts play once you are back.
- A Queue button on every skill and combat page opens Add a step with that page's action already picked. Options can turn it off.

## Hold 0.6.0
- Bury all and Open all on the Bank tab. A confirm line shows what goes first. Locked stacks and the amounts your rules keep are left alone.

## Loader 0.4.0
- The window kit moved into each mod, so the mods no longer need Astrolabe Loader. Window settings now live in `mods\windows.json` (moved over automatically). The log is now `AstrolabeLoader.log` in the game folder.

Tested on game version 0.11.7. Found a bug? Mods menu (F1) > Report a bug.
