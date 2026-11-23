// <copyright file="NativeCashShopResources.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.Properties;

using System.Globalization;
using System.Resources;

/// <summary>Localized display names for the native shop metadata plugins.</summary>
public static class NativeCashShopResources
{
    private static readonly ResourceManager _resources = new(typeof(NativeCashShopResources));

    /// <summary>Gets the catalog plugin name.</summary>
    public static string CatalogName => Get(nameof(CatalogName));

    /// <summary>Gets the catalog plugin description.</summary>
    public static string CatalogDescription => Get(nameof(CatalogDescription));

    /// <summary>Gets the product plugin name.</summary>
    public static string ProductName => Get(nameof(ProductName));

    /// <summary>Gets the product plugin description.</summary>
    public static string ProductDescription => Get(nameof(ProductDescription));

    private static string Get(string key) => _resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}
