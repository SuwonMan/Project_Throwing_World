using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ThrowingWorld.Core
{
    public sealed partial class RunProgress
    {
        private readonly ShopRules shopRules;
        // 있으면 추첨 대신 이 재고를 씁니다(튜토리얼).
        private readonly FixedShop fixedShop;
        public bool HasPendingShopPurchase { get; private set; }

        private ShopStock Stock(string nodeId) => Saved?.shops?.Find(stock => stock.nodeId == nodeId);

        public ShopStock GetShopStock(RunContentTicket ticket) =>
            IsShopTicket(ticket) ? Stock(ticket.NodeId)?.Copy() : null;

        private bool IsShopTicket(RunContentTicket ticket) =>
            Saved?.phase == RunPhase.Shop && Saved.Ticket.Equals(ticket);

        // Older saves are upgraded before the restored floor or shop is shown.
        public bool NeedsShopPreparation => shopRules != null && Saved != null && Current.IsActive &&
            (Saved.shopFloors?.Exists(item => item.floor == Saved.Floor) != true ||
                (Saved.phase == RunPhase.Shop && Stock(Saved.Ticket.NodeId) == null));

        public bool PrepareRestoredShop()
        {
            if (NeedsSave || !NeedsShopPreparation) return false;
            var candidate = Copy();
            PrepareShopFloor(candidate);
            if (candidate.phase == RunPhase.Shop) PrepareShopStock(candidate);
            return Commit(candidate);
        }

        private void PrepareShopFloor(RunCheckpoint candidate)
        {
            if ((shopRules == null && fixedShop == null) ||
                candidate.shopFloors?.Exists(item => item.floor == candidate.Floor) == true) return;
            candidate.shopFloors = new List<ShopFloor>(candidate.shopFloors ?? Enumerable.Empty<ShopFloor>())
            {
                fixedShop?.CreateFloor(candidate.Floor) ??
                    shopRules.CreateFloor(candidate.Floor, candidate.initialUnlocks ?? new List<string>())
            };
        }

        private void PrepareShopStock(RunCheckpoint candidate)
        {
            if ((shopRules == null && fixedShop == null) ||
                candidate.shops?.Exists(stock => stock.nodeId == candidate.Ticket.NodeId) == true) return;
            PrepareShopFloor(candidate);
            if (fixedShop != null)
            {
                candidate.shops = new List<ShopStock>(candidate.shops ?? Enumerable.Empty<ShopStock>())
                {
                    fixedShop.CreateStock(candidate.Ticket.NodeId)
                };
                return;
            }
            var floor = candidate.shopFloors.Find(item => item.floor == candidate.Floor);
            candidate.shops = new List<ShopStock>(candidate.shops ?? Enumerable.Empty<ShopStock>())
            {
                shopRules.RollStock(candidate.Ticket.NodeId, floor)
            };
        }

        public StatLevelChangeResult BuyShopStat(RunContentTicket ticket, CharacterStat stat, int price)
        {
            var stock = IsShopTicket(ticket) ? Stock(ticket.NodeId) : null;
            if (stock == null || stock.StatPrice(stat) != price || !stock.CanBuyStat || price > Saved.gold)
                return new StatLevelChangeResult(stat, 1, StatLevelChangeStatus.InvalidContent, Current?.StatLevels.GetLevel(stat));
            // 튜토리얼 상점의 1회 제한은 위의 일반 상점 조건과 따로 둡니다.
            if (stock.StatSaleClosed)
                return new StatLevelChangeResult(stat, 1, StatLevelChangeStatus.InvalidContent, Current?.StatLevels.GetLevel(stat));
            return ChangeStatLevel(stat, 1, stock, price);
        }

        public bool BuyShopWeapon(RunContentTicket ticket, string skillId, int price, int slot)
        {
            if (NeedsSave || writing || !IsShopTicket(ticket)) return false;
            var stock = Stock(ticket.NodeId);
            var offer = stock?.weapons.Find(item => item.skillId == skillId);
            if (offer == null || offer.sold || offer.price != price || price > Saved.gold) return false;
            var loadout = Saved.RewardSnapshot();
            if (!loadout.CanEquip(slot)) return false;

            var candidate = Copy();
            CopyEquipment(candidate);
            RecordReplacedWeapon(candidate, loadout, slot);
            Equip(candidate, slot, skillId, checked(LastEquipmentId(candidate) + 1), SkillAcquisition.Shop);
            var updated = stock.Copy();
            updated.weapons.Find(item => item.skillId == skillId).sold = true;
            RecordPurchase(candidate, updated, price);
            return Commit(candidate, goldChange: true, shopPurchase: true);
        }

        private void RecordPurchase(RunCheckpoint candidate, ShopStock stock, int price)
        {
            candidate.gold -= price;
            candidate.shops = new List<ShopStock>(Saved.shops);
            candidate.shops[candidate.shops.FindIndex(item => item.nodeId == stock.nodeId)] = stock;
        }

        private static void CopyEquipment(RunCheckpoint candidate)
        {
            candidate.slots = new List<RunSavedSlot>(candidate.slots);
            candidate.subs = new List<RunSavedSub>(candidate.subs ?? Enumerable.Empty<RunSavedSub>());
        }

        // 상점(BuyShopWeapon)과 이벤트(EquipEventWeapon)가 함께 쓰는 교체 무기 기록 규칙입니다.
        // A legacy or battle-owned instance still excludes its ID after it is replaced.
        // 시작 무기와 상점에서 산 무기는 기록하지 않습니다. 기록할 때만 획득 목록을 새로 만들어 candidate에 넣습니다.
        private static void RecordReplacedWeapon(RunCheckpoint candidate, RewardRun loadout, int slot)
        {
            var replaced = loadout.At(slot);
            if (string.IsNullOrEmpty(replaced) || RunSkillData.IsStartingWeapon(replaced) ||
                loadout.shopEquipmentSlots.Contains(slot)) return;
            candidate.acquiredRewards = new List<string>(loadout.acquired);
            if (!candidate.acquiredRewards.Contains(replaced)) candidate.acquiredRewards.Add(replaced);
        }

        private static int LastEquipmentId(RunCheckpoint candidate) =>
            Math.Max(candidate.slots.Max(slot => slot.instanceId),
                candidate.subs.Select(slot => slot.instanceId).DefaultIfEmpty().Max());

        private static void Equip(RunCheckpoint candidate, int slot, string skillId, int id, SkillAcquisition source)
        {
            if (slot < candidate.slots.Count)
                candidate.slots[slot] = new RunSavedSlot { instanceId = id, skillId = skillId, source = source };
            else
            {
                candidate.subs.RemoveAll(sub => sub.index == slot);
                candidate.subs.Add(new RunSavedSub { index = slot, instanceId = id, skillId = skillId, source = source });
            }
        }

        private static void ValidateShopState(RunCheckpoint data)
        {
            var floors = new HashSet<int>();
            if (data.shopFloors != null)
                foreach (var floor in data.shopFloors)
                {
                    var ids = new HashSet<string>();
                    if (floor == null || floor.floor < 1 || floor.floor > data.Floor || !floors.Add(floor.floor) ||
                        floor.table == null || floor.table.Any(weapon => weapon == null ||
                            string.IsNullOrWhiteSpace(weapon.skillId) || !ids.Add(weapon.skillId) ||
                            !Enum.IsDefined(typeof(ShopRarity), weapon.rarity) ||
                            !double.IsFinite(weapon.weight) || weapon.weight <= 0))
                        throw new InvalidDataException("Invalid shop floor probability table.");
                }
            if (data.shops == null || data.shops.Count == 0) return;
            var nodes = new HashSet<string>();
            var shopNodes = new Dictionary<string, int>();
            foreach (var stage in data.stages)
                foreach (var node in stage.content)
                    if (node.type == ThrowingWorld.StageMap.StageContent.Shop)
                        shopNodes.Add(RunCheckpoint.NodeId(stage.stageId, node.row, node.col), stage.layer);
            foreach (var stock in data.shops)
            {
                if (stock == null || string.IsNullOrEmpty(stock.nodeId) || !nodes.Add(stock.nodeId) ||
                    !shopNodes.TryGetValue(stock.nodeId, out int layer) || !floors.Contains(layer) ||
                    stock.hpPrice < 0 || stock.staminaPrice < 0 || stock.recoveryPrice < 0 ||
                    (stock.statPurchased && !stock.StatPrice(stock.purchasedStat).HasValue) ||
                    stock.statPurchases < 0 || stock.statPurchases > ShopStock.MaxStatPurchases ||
                    stock.weapons == null || stock.weapons.Count > 3)
                    throw new InvalidDataException("Invalid shop stock.");
                var table = data.shopFloors.Find(floor => floor.floor == layer).table;
                var ids = new HashSet<string>();
                if (stock.weapons.Any(offer => offer == null || offer.price < 0 || !ids.Add(offer.skillId) ||
                    !table.Exists(weapon => weapon.skillId == offer.skillId && weapon.rarity == offer.rarity)))
                    throw new InvalidDataException("Invalid shop offer.");
            }
        }
    }
}
