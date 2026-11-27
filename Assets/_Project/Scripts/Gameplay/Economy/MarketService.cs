using System;
using System.Collections.Generic;
using Emberfront.Core;
using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Service managing the Market economy and dynamic resource trading (Age of Empires III standard).
    /// Tracks fluctuating buy/sell prices for Food, Wood, and Stone against Gold (Coin).
    /// Pure Gameplay layer - separated from networking.
    /// </summary>
    public class MarketService : MonoBehaviour
    {
        public static MarketService Instance { get; private set; }

        public const int StandardBundleAmount = 100;
        public const int PriceShiftStep = 5;
        public const int MinBuyPrice = 50;
        public const int MaxBuyPrice = 250;
        public const int MinSellPrice = 25;
        public const int MaxSellPrice = 200;

        [System.Serializable]
        public class ResourceMarketRate
        {
            public int buyPrice = 120;  // Gold needed to buy 100 resources
            public int sellPrice = 80;  // Gold earned by selling 100 resources

            public ResourceMarketRate(int buy, int sell)
            {
                buyPrice = buy;
                sellPrice = sell;
            }
        }

        private readonly Dictionary<ResourceType, ResourceMarketRate> _rates = new Dictionary<ResourceType, ResourceMarketRate>
        {
            { ResourceType.Food, new ResourceMarketRate(120, 80) },
            { ResourceType.Wood, new ResourceMarketRate(120, 80) },
            { ResourceType.Stone, new ResourceMarketRate(120, 80) },
        };

        public static event Action<PlayerSlot, ResourceType, bool, int, int> OnTradeExecuted;
        public static event Action OnPricesChanged;

        public static MarketService EnsureExists()
        {
            if (Instance != null) return Instance;

            var found = UnityEngine.Object.FindAnyObjectByType<MarketService>();
            if (found != null)
            {
                Instance = found;
                return found;
            }

            var go = new GameObject("MarketService");
            return go.AddComponent<MarketService>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            ResetRates();
        }

        private void OnEnable()
        {
            if (Instance == null) Instance = this;
        }

        public void ResetRates()
        {
            _rates[ResourceType.Food] = new ResourceMarketRate(120, 80);
            _rates[ResourceType.Wood] = new ResourceMarketRate(120, 80);
            _rates[ResourceType.Stone] = new ResourceMarketRate(120, 80);
            OnPricesChanged?.Invoke();
        }

        public int GetBuyPrice(ResourceType type, int amount = StandardBundleAmount)
        {
            if (!_rates.TryGetValue(type, out var rate)) return 120;
            float ratio = (float)amount / StandardBundleAmount;
            return Mathf.Max(1, Mathf.RoundToInt(rate.buyPrice * ratio));
        }

        public int GetBuyPriceForPlayer(PlayerSlot slot, ResourceType type, int amount = StandardBundleAmount)
        {
            int raw = GetBuyPrice(type, amount);
            var player = PlayerState.Get(slot);
            int discount = player?.TechEffects != null ? player.TechEffects.MarketFeeDiscountGold : 0;
            if (discount <= 0) return raw;
            float ratio = (float)amount / StandardBundleAmount;
            int minAllowed = Mathf.Max(1, Mathf.RoundToInt(MinBuyPrice * ratio));
            return Mathf.Max(minAllowed, raw - Mathf.RoundToInt(discount * ratio));
        }

        public int GetSellPrice(ResourceType type, int amount = StandardBundleAmount)
        {
            if (!_rates.TryGetValue(type, out var rate)) return 80;
            float ratio = (float)amount / StandardBundleAmount;
            return Mathf.Max(1, Mathf.RoundToInt(rate.sellPrice * ratio));
        }

        public int GetSellPriceForPlayer(PlayerSlot slot, ResourceType type, int amount = StandardBundleAmount)
        {
            int raw = GetSellPrice(type, amount);
            var player = PlayerState.Get(slot);
            int bonus = player?.TechEffects != null ? player.TechEffects.MarketFeeDiscountGold : 0;
            if (bonus <= 0) return raw;
            float ratio = (float)amount / StandardBundleAmount;
            int maxAllowed = Mathf.Max(1, Mathf.RoundToInt(MaxSellPrice * ratio));
            return Mathf.Min(maxAllowed, raw + Mathf.RoundToInt(bonus * ratio));
        }

        public bool CanTrade(PlayerSlot slot, ResourceType resource, bool isBuy, int amount, out string reason)
        {
            reason = string.Empty;

            if (resource == ResourceType.Gold)
            {
                reason = "Altın doğrudan takas edilemez.";
                return false;
            }

            var player = PlayerState.Get(slot) ?? PlayerState.Local;
            if (player == null)
            {
                reason = "Oyuncu bulunamadı.";
                return false;
            }

            if (isBuy)
            {
                int goldCost = GetBuyPriceForPlayer(slot, resource, amount);
                if (player.Gold < goldCost)
                {
                    reason = $"Yetersiz Altın: {goldCost} Altın gerekiyor (Mevcut: {player.Gold}).";
                    return false;
                }
            }
            else
            {
                int currentResource = player.GetResource(resource);
                if (currentResource < amount)
                {
                    reason = $"Yetersiz Kaynak: {amount} gerekiyor (Mevcut: {currentResource}).";
                    return false;
                }
            }

            return true;
        }

        public bool TryExecuteTrade(PlayerSlot slot, ResourceType resource, bool isBuy, int amount, out string failReason)
        {
            failReason = string.Empty;

            if (!CanTrade(slot, resource, isBuy, amount, out failReason))
            {
                return false;
            }

            var player = PlayerState.Get(slot) ?? PlayerState.Local;
            if (player == null)
            {
                failReason = "Oyuncu bulunamadı.";
                return false;
            }

            if (!_rates.TryGetValue(resource, out var rate))
            {
                rate = new ResourceMarketRate(120, 80);
                _rates[resource] = rate;
            }

            int goldDiff;

            if (isBuy)
            {
                goldDiff = GetBuyPriceForPlayer(slot, resource, amount);
                // Deduct Gold, Add Resource
                player.TrySpendResources(new ResourceBag(0, 0, goldDiff, 0));
                player.AddResource(resource, amount);

                // AoE3 Market Dynamics: buying increases price
                rate.buyPrice = Mathf.Min(MaxBuyPrice, rate.buyPrice + PriceShiftStep);
                rate.sellPrice = Mathf.Min(MaxSellPrice, rate.sellPrice + PriceShiftStep);
            }
            else
            {
                goldDiff = GetSellPriceForPlayer(slot, resource, amount);
                // Deduct Resource, Add Gold
                ResourceBag cost = resource switch
                {
                    ResourceType.Food => new ResourceBag(0, amount, 0, 0),
                    ResourceType.Wood => new ResourceBag(amount, 0, 0, 0),
                    ResourceType.Stone => new ResourceBag(0, 0, 0, amount),
                    _ => ResourceBag.Zero
                };
                player.TrySpendResources(cost);
                player.AddResource(ResourceType.Gold, goldDiff);

                // AoE3 Market Dynamics: selling decreases price
                rate.buyPrice = Mathf.Max(MinBuyPrice, rate.buyPrice - PriceShiftStep);
                rate.sellPrice = Mathf.Max(MinSellPrice, rate.sellPrice - PriceShiftStep);
            }

            OnTradeExecuted?.Invoke(slot, resource, isBuy, amount, goldDiff);
            OnPricesChanged?.Invoke();

            return true;
        }
    }
}
