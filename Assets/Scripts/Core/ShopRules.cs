using System;
using System.Collections.Generic;
using System.Linq;

namespace ThrowingWorld.Core
{
    public enum ShopRarity { Normal = 1, Rare = 2, Legendary = 3 }

    [Serializable]
    public sealed class ShopCandidate
    {
        public int floor;
        public string skillId;
        public ShopRarity rarity;
        public bool needsUnlock;
    }

    [Serializable]
    public sealed class ShopWeightedWeapon
    {
        public string skillId;
        public ShopRarity rarity;
        public double weight;
    }

    [Serializable]
    public sealed class ShopWeaponOffer
    {
        public string skillId;
        public ShopRarity rarity;
        public int price;
        public bool sold;
    }

    [Serializable]
    public sealed class ShopStock
    {
        public string nodeId;
        public List<ShopWeaponOffer> weapons = new();
        public int hpPrice, staminaPrice, recoveryPrice;
        public bool statPurchased;
        public CharacterStat purchasedStat;
        // 튜토리얼 상점(FixedShop) 전용입니다. 일반 상점의 구매 횟수 규칙이 바뀌어도 능력치는 한 번만 팝니다.
        public bool oneStatPurchaseOnly;
        public bool StatSaleClosed => oneStatPurchaseOnly && statPurchased;

        public int? StatPrice(CharacterStat stat) => stat switch
        {
            CharacterStat.MaxHp => hpPrice,
            CharacterStat.MaxStamina => staminaPrice,
            CharacterStat.StaminaRegen => recoveryPrice,
            _ => null
        };

        internal ShopStock Copy()
        {
            var copy = (ShopStock)MemberwiseClone();
            copy.weapons = weapons.ConvertAll(offer => new ShopWeaponOffer
            {
                skillId = offer.skillId, rarity = offer.rarity, price = offer.price, sold = offer.sold
            });
            return copy;
        }
    }

    [Serializable]
    public sealed class ShopFloor
    {
        public int floor;
        public List<ShopWeightedWeapon> table = new();
    }

    [Serializable]
    public struct ShopPrice
    {
        public int amount;
        public int variance;

        public int Roll(float multiplier, Random random)
        {
            int varied = variance == 0 ? amount : checked(amount + random.Next(-variance, checked(variance + 1)));
            return checked((int)Math.Round(varied * (double)multiplier, MidpointRounding.AwayFromZero));
        }
    }

    public sealed class ShopRules
    {
        private readonly ShopCandidate[] candidates;
        private readonly ShopPrice[] weapons;
        private readonly ShopPrice[] stats;
        private readonly Func<int, float> multiplier;
        private readonly Random random;

        public ShopRules(ShopCandidate[] candidates, ShopPrice[] weapons, ShopPrice[] stats,
            Func<int, float> multiplier, Random random)
        {
            this.candidates = candidates;
            this.weapons = weapons;
            this.stats = stats;
            this.multiplier = multiplier;
            this.random = random;
        }

        internal ShopFloor CreateFloor(int floor, IReadOnlyCollection<string> unlocks)
        {
            var result = new ShopFloor { floor = floor };
            var eligible = candidates.Where(row => row.floor == floor && !RunSkillData.IsStartingWeapon(row.skillId) &&
                (!row.needsUnlock || unlocks.Contains(row.skillId)));
            foreach (var group in eligible.GroupBy(row => row.rarity).OrderBy(group => group.Key))
            {
                double total = group.Key switch
                {
                    ShopRarity.Normal => 80, ShopRarity.Rare => 15, ShopRarity.Legendary => 5,
                    _ => throw new InvalidOperationException($"Invalid shop rarity: {group.Key}.")
                };
                var ids = group.Select(row => row.skillId).Distinct().ToArray();
                foreach (var id in ids)
                    result.table.Add(new ShopWeightedWeapon { skillId = id, rarity = group.Key, weight = total / ids.Length });
            }
            return result;
        }

        internal ShopStock RollStock(string nodeId, ShopFloor floor)
        {
            float scale = multiplier(floor.floor);
            var stock = new ShopStock
            {
                nodeId = nodeId,
                hpPrice = stats[0].Roll(scale, random),
                staminaPrice = stats[1].Roll(scale, random),
                recoveryPrice = stats[2].Roll(scale, random)
            };
            var remaining = new List<ShopWeightedWeapon>(floor.table);
            while (remaining.Count > 0 && stock.weapons.Count < 3)
            {
                double roll = random.NextDouble() * remaining.Sum(x => x.weight);
                int index = 0;
                while (index < remaining.Count - 1 && roll >= remaining[index].weight)
                    roll -= remaining[index++].weight;
                var selected = remaining[index];
                remaining.RemoveAt(index);
                stock.weapons.Add(new ShopWeaponOffer
                {
                    skillId = selected.skillId, rarity = selected.rarity,
                    price = weapons[(int)selected.rarity - 1].Roll(scale, random)
                });
            }
            return stock;
        }
    }
}
