# Astrolabe Spyglass

Look up any item without leaving the game. Built on Astrolabe Loader. **F10** opens it (rebindable in the F1 Mods menu).

- **Search** every item by name, or hover an item anywhere in the game (bank, shop, drop list) and press **F10** to open it.
- **In the game's tooltips:** a "How to get it" panel under every item tooltip: the first few ways with their skill icons, what you can do now first with about how many an hour (with Course), locked ways dimmed with what they need, chances in the game's rarity colors, and the open Mastery Guild tasks the item counts toward. Show it always, only while holding Shift, or never.
- **Shift+F10** over an item plans it in Course.
- **Recipe rates** (an option, off at first): on every recipe card of Smithing, Crafting, Fletching, Runecrafting, Beastcrafting, Cooking, Herblore and Firemaking, and every tree, rock, fishing spot, thieving target, agility course, hunting animal and constellation, its XP, gold or profit per hour, the best you can do in gold; hover the card's XP for the whole hour (made, used, sell value, profit, time per action, HP lost and food eaten, how long your bank, bait or food lasts). Same numbers as Course's planner, from the game's own stats with your bonuses.
- **How to get it:** recipes, monster and dungeon drops (with amounts and chances), chests, shops and quest rewards.
- **Used for:** everything that takes it as an ingredient or cost, and how many.
- **Needed to unlock or do:** actions and purchases that require it.
- How many you have and what it sells for.
- **Plan it in Course:** opens Course's planner on the item with the amount you set (needs Astrolabe Course).
- **Open in the wiki** for the full page. Double-click a line to look that item up, or to open it in the wiki; **Back** returns.

The item data comes from Astrolabe Tools when it runs on this PC, otherwise from the wiki's `spyglass.json`. A copy is kept in `mods\Spyglass` for offline use and refreshed once a day.

Other mods can open an item in Spyglass with `Messages.Publish("spyglass.show", "item id")`.
