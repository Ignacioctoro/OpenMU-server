// <copyright file="CashShopCatalogHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.CashShop;

using System.Runtime.InteropServices;
using System.Text.Json;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.CashShop;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.Network.Packets.CashShopExtended;
using MUnique.OpenMU.PlugIns;

/// <summary>Read-only catalog for the native MonoGame shop. Purchases use the S6 actions.</summary>
[PlugIn]
[Display(Name = nameof(NativeCashShopResources.CatalogName), Description = nameof(NativeCashShopResources.CatalogDescription), ResourceType = typeof(NativeCashShopResources))]
[Guid("57FC8485-AB49-41F9-B862-6B096DA2E8A2")]
[BelongsToGroup(CashShopGroupHandlerPlugIn.GroupKey)]
internal sealed class CashShopCatalogHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <inheritdoc />
    public bool IsEncryptionExpected => false;

    /// <inheritdoc />
    public byte Key => CashShopCatalogRequestExtended.SubCode;

    /// <inheritdoc />
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if ((packet.Length != 13 && packet.Length != 17) || !player.IsCashShopOpen || player.SelectedCharacter is not { } character)
        {
            return;
        }

        // Older MonoGame clients did not send a category; keep their All view working.
        if (packet.Length == 13)
        {
            var extended = new byte[17];
            packet.Span.CopyTo(extended);
            packet = extended;
        }

        CashShopCatalogRequestExtended message = packet;
        int request = unchecked((int)message.RequestId);
        int page = (int)Math.Min(message.Page, int.MaxValue);
        byte filter = message.Filter;
        int category = unchecked((int)message.Category);
        if (category is < 0 or > 11) return;
        var settings = CashShopFeaturePlugIn.GetSettings(player.GameContext)?.Catalog ?? new CashShopCatalogSettings();
        if (filter > 2 && filter != byte.MaxValue)
        {
            return;
        }

        var packages = player.GameContext.Configuration.CashShopConfiguration?.Packages
            .Where(p => p.IsForSale && settings.CanUse(player, p.CoinType)
                && (filter == byte.MaxValue || (int)p.CoinType == filter)
                && MatchesCategory(p, category, settings))
            .OrderBy(p => p.PackageSequence).ToArray() ?? [];
        int pages = Math.Max(1, (packages.Length + 8) / 9);
        page = Math.Clamp(page, 1, pages);
        await SendAsync(player, this.Key, new
        {
            CharacterName = character.Name,
            Request = request,
            Page = page,
            Pages = pages,
            Filter = (int)filter,
            Category = category,
            Currencies = Enumerable.Range(0, 3).Select(coin => new
            {
                Coin = coin,
                Visible = settings.GetAccess((CashShopCoinType)coin) != 2 || settings.CanUse(player, (CashShopCoinType)coin),
                Enabled = settings.CanUse(player, (CashShopCoinType)coin),
            }).ToArray(),
            Packages = packages.Skip((page - 1) * 9).Take(9).Select(p => new
            {
                Sequence = p.PackageSequence,
                Name = Limit(p.Name.GetTranslation(player.Culture) ?? string.Empty),
                Coin = (int)p.CoinType,
                p.Price,
                Bundle = p.IsBundle,
                Products = p.Products.Select(product => Describe(player, product)).ToArray(),
            }).ToArray(),
        }).ConfigureAwait(false);
    }

    internal static object Describe(Player player, CashShopProduct product) => new
    {
        Sequence = product.ProductSequence,
        Option = product.PriceSequence,
        Name = Limit(product.ItemDefinition?.GetNameForLevel(product.ItemLevel) ?? string.Empty),
        Group = (int?)product.ItemDefinition?.Group ?? -1,
        Number = (int?)product.ItemDefinition?.Number ?? -1,
        Level = (int)product.ItemLevel,
        product.Quantity,
        product.Price,
        Duration = product.Duration.TotalSeconds,
        Available = CashShopProductDelivery.CanDeliver(player.GameContext, product),
    };

    internal static async ValueTask SendAsync(Player player, byte subCode, object message)
    {
        if (player is not RemotePlayer { Connection: { Connected: true } connection })
        {
            return;
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(message);
        if (payload.Length > ushort.MaxValue - 5)
        {
            // Never silently truncate a bundle or price option list.
            payload = JsonSerializer.SerializeToUtf8Bytes(new { ErrorCode = 1 });
        }

        if (subCode == CashShopCatalogRequestExtended.SubCode)
        {
            await connection.SendCashShopCatalogSnapshotExtendedAsync(payload).ConfigureAwait(false);
        }
        else
        {
            await connection.SendCashShopProductSnapshotExtendedAsync(payload).ConfigureAwait(false);
        }
    }

    private static bool MatchesCategory(CashShopPackage package, int category, CashShopCatalogSettings settings)
    {
        if (category == 0) return true;
        if (settings.PackageCategories is { } overrides && overrides.TryGetValue(package.PackageSequence, out var categories))
        {
            return categories?.Contains(category) == true;
        }

        var items = package.Products.Select(p => p.ItemDefinition).OfType<ItemDefinition>().ToArray();
        bool IsPet(ItemDefinition item) => item.ItemSlot?.ItemSlots.Contains(settings.PetSlot) == true
            || item.Group == settings.AdditionalPetGroup && settings.AdditionalPetNumbers?.Contains(item.Number) == true;
        bool IsSocket(ItemDefinition item) => item.Group == settings.SocketMaterialGroup
            && settings.SocketMaterialNumbers?.Contains(item.Number) == true;
        bool IsJewelry(ItemDefinition item) => settings.JewelrySlots is { } slots
            && item.ItemSlot?.ItemSlots.Any(slots.Contains) == true;
        var equipment = items.Where(i => i.Group <= 12 && !IsPet(i) && !IsSocket(i) && !IsJewelry(i) && i.QualifiedCharacters.Any()).ToArray();
        return category switch
        {
            // All equipment in a bundle must be wearable by the class.
            >= 1 and <= 7 => equipment.Length > 0 && equipment.All(i => i.QualifiedCharacters.Any(c => c.Number / 16 == category - 1)),
            9 => items.Any(IsPet),
            10 => items.Any(IsSocket),
            11 => items.Any(IsJewelry),
            8 => equipment.Length == 0 && !items.Any(IsPet) && !items.Any(IsSocket) && !items.Any(IsJewelry),
            _ => false,
        };
    }

    private static string Limit(string value) => value.Length <= 120 ? value : value[..120];
}
