// <copyright file="CashShopCatalogHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.CashShop;

using System.Runtime.InteropServices;
using System.Text.Json;
using MUnique.OpenMU.DataModel.Configuration;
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
        if (packet.Length != 13 || !player.IsCashShopOpen || player.SelectedCharacter is not { } character)
        {
            return;
        }

        CashShopCatalogRequestExtended message = packet;
        int request = unchecked((int)message.RequestId);
        int page = (int)Math.Min(message.Page, int.MaxValue);
        byte filter = message.Filter;
        if (filter > 2 && filter != byte.MaxValue)
        {
            return;
        }

        var packages = player.GameContext.Configuration.CashShopConfiguration?.Packages
            .Where(p => p.IsForSale && (filter == byte.MaxValue || (int)p.CoinType == filter))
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

    private static string Limit(string value) => value.Length <= 120 ? value : value[..120];
}
