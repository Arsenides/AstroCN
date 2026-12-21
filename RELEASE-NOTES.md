Extract the zips into the Melvor Idle 2 game folder (next to the game's program): the loader first, then any mods. `AstrolabeAll` has everything. Linux and Steam Deck: the `-Linux-` zips for the native game, the Windows zips under Proton; mod zips are the same on both. Mac with Apple Silicon: don't extract the zips; close the game and paste `curl -fsSL https://raw.githubusercontent.com/Arsenides/AstroCN/main/Install-Release.sh | bash` into Terminal, which installs the `-Mac-` zips. Close the game first when updating; your settings are kept.

Already using Melvor Mod Loader? Keep it and extract only the mod zips you want. Astrolabe mods now run on either loader. Update all Astrolabe mods together with this release.

## 0.5.13.1
第一版完整简体中文汉化版（基于上游 0.5.13）。把 zip 解压到 Melvor Idle 2 游戏目录即可，安装方式与上游相同；先关游戏。

- 完整汉化：加载器（模组菜单、更新检查、问题报告、主题预览）、通用界面组件，以及锚点、信标、海图、航线、水手、货舱、航海日志、望远镜八个模组的界面文本、帮助与导览。术语遵循游戏官方简体中文翻译。
- 更新检查改为查询本仓库（Arsenides/AstroCN）的发布；「获取更新」打开本仓库的发布页。
- 版本号采用「上游版本.汉化修订」：本次为 0.5.13.1；之后仅汉化修订时第 4 段递增（0.5.13.2…），跟进上游新版本时重置为 0.5.14.1 之类。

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
