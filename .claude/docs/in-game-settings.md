# In-game settings: open research (parked 2026-11-21)

The user wants admins to adjust `Settings.xml` in game. Implementation is on hold until mod-menu frameworks have
been researched. Ask the user with a prompt card before building anything.

## Research to do: mod-menu frameworks
- Candidates: **Text HUD API** (its mod menu opens from chat) and **Rich HUD Framework** (its own mod terminal).
  Look for others too.
- For each one, find out:
  - whether it works today: a recent update, popular over the last 3 months, and recent comments (the author's above
    all) showing no unfixed breakage, per the user's Workshop rule;
  - its API for a settings page (numbers, toggles, pick lists, typed text);
  - whether it works on clients of a dedicated server;
  - what it costs to make it a required dependency.
- Record every one found in `~/Projects/SE-Tools-Catalog.md`, dated.

## Already decided, whichever UI is chosen
- **Permissions:** only admins (promote level Admin or higher, or the single-player host) may change settings.
  Every change is re-checked on the server.
- **Saving:** a new request carries the edited `Settings`. The server runs `Settings.Validate`, applies the settings
  at once and writes `Settings.xml`. Hand edits while the world is stopped stay supported.
- **When changes take effect:**
  - caps and the redeploy range: the next reconcile pass;
  - price and offer settings: the next offer refresh (posted offers keep their price);
  - bot type, weapons and chat set: the next spawn (`BotFactory.Init` again).
- **Lowered caps** never dismiss anyone. They only block new hires and assignments.

## Other options proposed (user skipped them for now)
- **A. Settings page in the crew screen** (an admin-only button on `MyModScreen`):
  - widgets: steppers, toggles, pick lists filled from loaded definitions;
  - no dependency, and the page model goes in `Core` with harness checks;
  - admins must stand at a crew block to open it. Text boxes are possible: the ModAPI's `IMyInput.TextInput` gives
    the typed characters (found 2026-12-06).
- Framework candidates found 2026-12-06 (Rich HUD Master, Text HUD API, TouchScreenAPI): see the "Mods that act as
  tools or APIs" table in `~/Projects/SE-Tools-Catalog.md`.
- **B. Admin-only terminal controls** on medical rooms and survival kits:
  - native widgets with typing, and the least code;
  - but world settings appear as if they belonged to one block, and add clutter to every crew block's terminal.
