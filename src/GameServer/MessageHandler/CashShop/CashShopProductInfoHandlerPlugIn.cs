// <copyright file="CashShopProductInfoHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.CashShop;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.Network.Packets.CashShopExtended;
using MUnique.OpenMU.PlugIns;

/// <summary>Resolves names of storage entries even when their package is no longer for sale.</summary>
[PlugIn]
[Display(Name = nameof(NativeCashShopResources.ProductName), Description = nameof(NativeCashShopResources.ProductDescription), ResourceType = typeof(NativeCashShopResources))]
[Guid("D0BFC413-0A68-437C-B357-B64363E20320")]
[BelongsToGroup(CashShopGroupHandlerPlugIn.GroupKey)]
internal sealed class CashShopProductInfoHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <inheritdoc />
    public bool IsEncryptionExpected => false;

    /// <inheritdoc />
    public byte Key => CashShopProductRequestExtended.SubCode;

    /// <inheritdoc />
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length != 16 || !player.IsCashShopOpen || player.SelectedCharacter is not { } character)
        {
            return;
        }

        CashShopProductRequestExtended message = packet;
        int request = unchecked((int)message.RequestId);
        int sequence = unchecked((int)message.Sequence);
        int option = unchecked((int)message.Option);
        var product = player.GameContext.Configuration.CashShopConfiguration?.Packages
            .SelectMany(p => p.Products).FirstOrDefault(p => p.ProductSequence == sequence && p.PriceSequence == option);
        await CashShopCatalogHandlerPlugIn.SendAsync(player, this.Key, new
        {
            CharacterName = character.Name,
            Request = request,
            Sequence = sequence,
            Option = option,
            Product = product is null ? null : CashShopCatalogHandlerPlugIn.Describe(player, product),
        }).ConfigureAwait(false);
    }
}
