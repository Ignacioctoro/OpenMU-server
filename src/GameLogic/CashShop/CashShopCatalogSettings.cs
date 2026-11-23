// <copyright file="CashShopCatalogSettings.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.CashShop;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;

/// <summary>Catalog access and classification without changing persisted item definitions.</summary>
public class CashShopCatalogSettings
{
    /// <summary>Gets or sets WCoin C access: 0 disabled, 1 everyone, 2 game masters only.</summary>
    public int WCoinCAccess { get; set; } = 1;

    /// <summary>Gets or sets WCoin P access: 0 disabled, 1 everyone, 2 game masters only.</summary>
    public int WCoinPAccess { get; set; }

    /// <summary>Gets or sets Goblin Points access: 0 disabled, 1 everyone, 2 game masters only.</summary>
    public int GoblinPointsAccess { get; set; }

    /// <summary>Gets or sets explicit categories by package sequence. Empty arrays leave a package only in All.</summary>
    /// <remarks>0 All; 1 DW; 2 DK; 3 Elf; 4 MG; 5 DL; 6 Summoner; 7 RF; 8 Extras; 9 Pets; 10 Seeds/Sockets; 11 Jewelry.</remarks>
    public Dictionary<int, int[]> PackageCategories { get; set; } = new();

    /// <summary>Gets or sets the item group containing seeds, spheres and seed spheres.</summary>
    public int SocketMaterialGroup { get; set; } = 12;

    /// <summary>Gets or sets socket material numbers. Defaults match the S6 socket initialization.</summary>
    public int[] SocketMaterialNumbers { get; set; } = Enumerable.Range(60, 6).Concat(Enumerable.Range(70, 5)).Concat(Enumerable.Range(100, 30)).ToArray();

    /// <summary>Gets or sets the equipment slot used by pets and mounts.</summary>
    public int PetSlot { get; set; } = 8;

    /// <summary>Gets or sets the equipment slots used to classify necklaces and rings as jewelry.</summary>
    public int[] JewelrySlots { get; set; } = [9, 10, 11];

    /// <summary>Gets or sets the additional pet item group (the dark raven uses a weapon slot).</summary>
    public int AdditionalPetGroup { get; set; } = 13;

    /// <summary>Gets or sets additional pet item numbers.</summary>
    public int[] AdditionalPetNumbers { get; set; } = [5];

    /// <summary>Gets the access mode of a currency.</summary>
    public int GetAccess(CashShopCoinType coin) => (int)coin switch
    {
        0 => this.WCoinCAccess,
        1 => this.WCoinPAccess,
        2 => this.GoblinPointsAccess,
        _ => 0,
    };

    /// <summary>Determines whether the character may spend the currency.</summary>
    public bool CanUse(Player player, CashShopCoinType coin) => this.GetAccess(coin) switch
    {
        1 => true,
        2 => player.SelectedCharacter?.CharacterStatus == CharacterStatus.GameMaster,
        _ => false,
    };
}
