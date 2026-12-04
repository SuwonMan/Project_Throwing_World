using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    /// <summary>난수 없이 정해진 재고와 가격을 쓰는 상점입니다(튜토리얼).</summary>
    public sealed class FixedShop
    {
        private readonly (string skillId, int price)[] weapons;
        private readonly int hpPrice, staminaPrice, recoveryPrice;

        public FixedShop(IReadOnlyList<(string skillId, int price)> weapons, int hpPrice, int staminaPrice, int recoveryPrice)
        {
            if (weapons == null || weapons.Count > 3) throw new ArgumentException("A shop sells at most 3 weapons.", nameof(weapons));
            this.weapons = new (string, int)[weapons.Count];
            for (int i = 0; i < weapons.Count; i++) this.weapons[i] = weapons[i];
            this.hpPrice = hpPrice;
            this.staminaPrice = staminaPrice;
            this.recoveryPrice = recoveryPrice;
        }

        internal ShopFloor CreateFloor(int floor)
        {
            var result = new ShopFloor { floor = floor, table = new List<ShopWeightedWeapon>() };
            foreach (var (skillId, _) in weapons)
                result.table.Add(new ShopWeightedWeapon { skillId = skillId, rarity = ShopRarity.Normal, weight = 1 });
            return result;
        }

        internal ShopStock CreateStock(string nodeId)
        {
            var stock = new ShopStock
            {
                nodeId = nodeId, hpPrice = hpPrice, staminaPrice = staminaPrice, recoveryPrice = recoveryPrice,
                oneStatPurchaseOnly = true
            };
            foreach (var (skillId, price) in weapons)
                stock.weapons.Add(new ShopWeaponOffer { skillId = skillId, rarity = ShopRarity.Normal, price = price });
            return stock;
        }
    }
}
