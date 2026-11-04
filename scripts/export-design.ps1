$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path $PSScriptRoot -Parent
$sources = @(Get-ChildItem -LiteralPath $root -Filter '*V2.0.docx')
if ($sources.Count -ne 1) { throw 'Expected exactly one V2.0 DOCX in repository root.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($sources[0].FullName)
$designDir = Join-Path $root 'docs/design'
$mediaDir = Join-Path $designDir 'media'
[System.IO.Directory]::CreateDirectory($mediaDir) | Out-Null
function Read-Entry([string]$Name) {
    $reader = [System.IO.StreamReader]::new($archive.GetEntry($Name).Open())
    try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}
try {
    [xml]$document = Read-Entry 'word/document.xml'
    [xml]$relations = Read-Entry 'word/_rels/document.xml.rels'
    $ns = [System.Xml.XmlNamespaceManager]::new($document.NameTable)
    $ns.AddNamespace('w', 'http://schemas.openxmlformats.org/wordprocessingml/2006/main')
    $ns.AddNamespace('a', 'http://schemas.openxmlformats.org/drawingml/2006/main')
    $ns.AddNamespace('r', 'http://schemas.openxmlformats.org/officeDocument/2006/relationships')
    $relationMap = @{}
    foreach ($relation in $relations.Relationships.Relationship) { $relationMap[$relation.Id] = $relation.Target }
    $builder = [System.Text.StringBuilder]::new()
    [void]$builder.AppendLine('# V2.0 design read-only text and figure export')
    [void]$builder.AppendLine('')
    [void]$builder.AppendLine('Source: root V2.0 DOCX. This is a reading aid, not a new approved design revision. Original DOCX governs formatting; ADR-0001 supplies implementation details.')
    [void]$builder.AppendLine('')
    $hash = (Get-FileHash -LiteralPath $sources[0].FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    [void]$builder.AppendLine("Source SHA-256: $hash")
    [void]$builder.AppendLine('')
    $script:paragraphCount = 0
    $script:imageCount = 0
    function Get-ParagraphText($Paragraph) {
        $script:paragraphCount++
        return (($Paragraph.SelectNodes('.//w:t', $ns) | ForEach-Object { $_.InnerText }) -join '')
    }
    function Append-Images($Node) {
        foreach ($blip in $Node.SelectNodes('.//a:blip', $ns)) {
            $id = $blip.GetAttribute('embed', 'http://schemas.openxmlformats.org/officeDocument/2006/relationships')
            $fileName = [System.IO.Path]::GetFileName([string]$relationMap[$id])
            if (-not $fileName) { throw 'Unresolved figure relationship.' }
            $script:imageCount++
            [void]$builder.AppendLine("![V2.0 figure $script:imageCount](media/$fileName)")
            [void]$builder.AppendLine('')
        }
    }
    foreach ($node in $document.SelectSingleNode('//w:body', $ns).ChildNodes) {
        if ($node.LocalName -eq 'p') {
            $text = Get-ParagraphText $node
            if ($text) {
                $style = $node.SelectSingleNode('./w:pPr/w:pStyle', $ns)
                if ($null -ne $style) {
                    $styleName = $style.GetAttribute('val', 'http://schemas.openxmlformats.org/wordprocessingml/2006/main')
                    if ($styleName -match '^Heading([1-6])$') { $text = ('#' * ([int]$Matches[1] + 1)) + ' ' + $text }
                }
                [void]$builder.AppendLine($text)
                [void]$builder.AppendLine('')
            }
            Append-Images $node
        }
        elseif ($node.LocalName -eq 'tbl') {
            $rows = @($node.SelectNodes('./w:tr', $ns))
            $rowNumber = 0
            foreach ($row in $rows) {
                $cells = @($row.SelectNodes('./w:tc', $ns))
                $values = @($cells | ForEach-Object {
                    $cell = $_
                    $parts = @($cell.SelectNodes('.//w:p', $ns) | ForEach-Object { Get-ParagraphText $_ })
                    ($parts -join '<br>').Replace('|', '\|')
                })
                [void]$builder.AppendLine('| ' + ($values -join ' | ') + ' |')
                if ($rowNumber -eq 0) { [void]$builder.AppendLine('| ' + ((@($cells | ForEach-Object { '---' })) -join ' | ') + ' |') }
                $rowNumber++
            }
            [void]$builder.AppendLine('')
            Append-Images $node
        }
    }
    foreach ($entry in $archive.Entries) {
        if ($entry.FullName -like 'word/media/*' -and $entry.Length -gt 0) {
            $target = Join-Path $mediaDir ([System.IO.Path]::GetFileName($entry.FullName))
            $inputStream = $entry.Open()
            $outputStream = [System.IO.File]::Create($target)
            try { $inputStream.CopyTo($outputStream) } finally { $inputStream.Dispose(); $outputStream.Dispose() }
        }
    }
    $expected = $document.SelectNodes('//w:body//w:p', $ns).Count
    if ($script:paragraphCount -ne $expected) { throw "Paragraph mismatch: $script:paragraphCount vs $expected" }
    $output = Join-Path $designDir 'V2.0-extracted.md'
    [System.IO.File]::WriteAllText($output, $builder.ToString().TrimEnd() + "`n", [System.Text.UTF8Encoding]::new($false))
    Write-Host "Exported $script:paragraphCount paragraphs and $script:imageCount figures to $output"
}
finally { $archive.Dispose() }
