$ErrorActionPreference = 'Stop'
# Regenerates this native extension and its packet tests without a build.
$packetRoot = $PSScriptRoot
foreach ($kind in @('Structs', 'RefStructs', 'Extensions', 'Tests')) {
    $file = switch ($kind) {
        'Structs' { 'CashShopExtendedPackets.cs' }
        'RefStructs' { 'CashShopExtendedPacketsRef.cs' }
        'Extensions' { 'CashShopExtendedConnectionExtensions.cs' }
        'Tests' { 'CashShopExtendedPacketTests.cs' }
    }
    $destination = if ($kind -eq 'Tests') {
        Join-Path $packetRoot "../../../tests/MUnique.OpenMU.Network.Packets.Tests/$file"
    } else {
        Join-Path $packetRoot $file
    }
    $transform = [System.Xml.Xsl.XslCompiledTransform]::new()
    $transform.Load((Join-Path $packetRoot "Generate$kind.xslt"), [System.Xml.Xsl.XsltSettings]::Default, [System.Xml.XmlUrlResolver]::new())
    $arguments = [System.Xml.Xsl.XsltArgumentList]::new()
    $arguments.AddParam('resultFileName', '', $file)
    $arguments.AddParam('subNamespace', '', 'CashShopExtended')
    if ($kind -eq 'Tests') { $arguments.AddParam('testClassName', '', 'CashShopExtendedPacketTests') }
    $writer = [System.Xml.XmlWriter]::Create($destination, $transform.OutputSettings)
    try { $transform.Transform((Join-Path $packetRoot 'CashShopExtendedPackets.xml'), $arguments, $writer) }
    finally { $writer.Dispose() }
    # Normalize whitespace emitted by the shared XSLT.
    $body = [regex]::Replace([IO.File]::ReadAllText($destination), '(?m)[ \t]+(?=\r?$)', '')
    [IO.File]::WriteAllText($destination, $body, [Text.UTF8Encoding]::new($false))
}
