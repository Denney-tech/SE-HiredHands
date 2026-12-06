# Broker research (Phase 14, 2026-12-06; decompiled 1.211)

Engine facts for the Broker role's away-team work at economy stations. Sources: `MyStoreBlock`, `MyStoreItem`,
`MyFactionTypeBaseStrategy`, `MySessionComponentEconomy`, `MySessionComponentContractSystem`, `MyContractBlock`,
`SessionComponents_Economy.sbc`, `ContractTypes_Economy.sbc`, `MyObjectBuilder_FactionTypeDefinition`.

## Station stores
- A station's store items are `MyFactionStation.StoreItems` (`MySession.Static.Factions.GetStationByGridId`). Each
  `MyStoreItem` has the item, `Amount`, `PricePerUnit`, `PreviousPricePerUnit`, `PricePerUnitDiscount`, `ItemType`
  (PhysicalItem, Oxygen, Hydrogen, Grid) and `StoreItemType`: **Offer** (the station sells) or **Order** (it buys).
- **Prices** move every economy tick (`EconomyTickInSeconds`), against the item's minimal (cost) price
  (`MySessionComponentEconomy.GetMinimumItemPrice`):
  - an offer starts at 1.35x cost; while it barely sells it falls 7.5-15% a tick, down to 0.85x cost, and the game
    then shows `PricePerUnitDiscount` (the share below cost); selling out raises it 5-10%;
  - an order starts at 0.8x cost and climbs to 1.1x cost (`OrderPriceOverMinimumMultiplier`) while unfilled.
  - So "buy low" is an offer under cost (up to 15%), "sell high" an order over cost (up to 10%). An offer at one
    station under an order at another is a profit for whoever carries it.
- **Reputation:** a player whose faction is friendly with the station's (rep 500-1500) pays less for offers and
  gets more for orders, scaled by rep (`GetOffersFriendlyBonus`, `GetOrdersFriendlyBonus`). There is no haggling.
- **A purchase** (`BuyFromStation`, server): the item goes into an inventory the buyer may use (its own character,
  or a grid it is a big owner of); `Amount` drops; the price leaves the **buyer identity's** account and goes to the
  station faction's. **A sale** (`SellToStation`) is the reverse and needs the station faction's balance to cover it.
  The server halves are private methods behind multiplayer events from a player; a plugin can do the same steps
  directly (item move, `Amount`, `MyBankingSystem.ChangeBalance`).
- Identities and factions each have bank accounts (`MyBankingSystem`). NPC station factions recover toward 1 billion
  credits each tick.
- Players remember the stations they visited (`MyIdentity.AddVisitedStation`, set when a player opens a store).

## Contracts
- Contracts are listed per contract block or station (`GetAvailableContractsForBlock`, `...ForFactionStation`). They
  are accepted for an **identity** (`AcceptContract(identityId, contractId)`, or `ActivateContract`), which pays the
  collateral and becomes an owner. The limit is 3 active contracts per identity (`ContractPerPlayerLimit`), so a bot
  identity has its own 3.
- Vanilla types (`ContractTypes_Economy.sbc`):
  - **deliveries** (`Deliver_*`): a package item goes into the acceptor's character inventory and is handed in at
    another station's contract block;
  - **acquisitions** (`ObtainAndDeliver*`, `BulkAcquisition*`): bring items (ores, ingots, components, bottles, food)
    to the block; finished from an inventory the acceptor may use;
  - **grid hauling** (`GridHauling_*`): move a ship;
  - **combat** (`Hunt` a player, `PvEBounty_*` NPC ships), **escort**, **find** (a datapad's location), **repair**,
    **salvage**.
  - Rewards from `MinimumMoney` and the reputation multipliers; failing costs `FailReputationPrice`.
- A mod can add its own contracts (ModAPI `IMyContractSystem.AddContract` with `IMyContractAcquisition`,
  `IMyContractHauling`, `IMyContractCustom`, ... at a station or block), with any reward.
- Finishing: `MyContractBlock.FinishContract` (server event from a player) checks the owner and the condition
  (package in the character's inventory; items removed from the target entity) and pays through
  `MySessionComponentContractSystem.FinishContract`.

## What this means for a broker on an away team
- It can read every store's prices server-side and compare them with cost and with stations the faction visited.
- It can trade in person (its own identity or the leader's) by doing the store's steps itself; a haggled price is
  this mod's own rule, applied when it moves the credits.
- As its own identity it can accept and finish the contracts it can do alone (deliveries it carries, acquisitions
  it fills from the vehicle's cargo), with 3 slots of its own; contracts that need the player (combat, escort,
  repair, find, salvage) would be accepted in the leader's name, within the leader's 3.
- Everything needs `EnableEconomy` and NPC trade stations.
