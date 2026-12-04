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
        // 이 후보가 원래 속한 드랍 풀의 층입니다. 0이면 floor와 같습니다(예전 저장/자산 호환).
        public int sourceFloor;
        public string skillId;
        public ShopRarity rarity;
        public bool needsUnlock;

        public int SourceFloor => sourceFloor > 0 ? sourceFloor : floor;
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
        // 상점 하나에서 스텟을 살 수 있는 최대 횟수입니다.
        public const int MaxStatPurchases = 2;

        // statPurchased/purchasedStat은 예전 저장과의 호환을 위해 남겨 둡니다(마지막으로 산 스텟).
        public bool statPurchased;
        public CharacterStat purchasedStat;
        public int statPurchases;

        // 예전 저장은 statPurchases가 0이고 statPurchased만 true이므로 1번 산 것으로 칩니다.
        public int StatPurchaseCount => statPurchases > 0 ? statPurchases : (statPurchased ? 1 : 0);
        public bool CanBuyStat => StatPurchaseCount < MaxStatPurchases;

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

        public ShopFloor CreateFloor(int floor, IReadOnlyCollection<string> unlocks)
        {
            var result = new ShopFloor { floor = floor };
            var eligible = candidates.Where(row => row.floor == floor && !RunSkillData.IsStartingWeapon(row.skillId) &&
                (!row.needsUnlock || unlocks.Contains(row.skillId))).ToList();
            // 상품 확률은 등급이 아니라 "어느 층의 드랍 풀에서 왔는가"로 나눕니다.
            // 풀이 2개면 각각 50%, 3개면 각각 33.3%이고, 한 풀 안에서는 스킬마다 같은 확률입니다.
            var pools = eligible.GroupBy(row => row.SourceFloor).OrderBy(group => group.Key).ToList();
            foreach (var pool in pools)
            {
                double total = 100.0 / pools.Count;
                var skills = pool.GroupBy(row => row.skillId).Select(group => group.First()).ToList();
                foreach (var skill in skills)
                {
                    if (!Enum.IsDefined(typeof(ShopRarity), skill.rarity))
                        throw new InvalidOperationException($"Invalid shop rarity: {skill.rarity}.");
                    result.table.Add(new ShopWeightedWeapon { skillId = skill.skillId, rarity = skill.rarity, weight = total / skills.Count });
                }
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
