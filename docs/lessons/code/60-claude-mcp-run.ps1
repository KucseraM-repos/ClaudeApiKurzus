# 60. lecke: a DocumentMcpServer a terminálos Claude Code-ban (print mód, tiszta környezet).
$names = @(Get-ChildItem env: | Where-Object { $_.Name -match '^(ANTHROPIC|CLAUDE|DISABLE_|MCP_)' } | ForEach-Object Name)
foreach ($n in $names) { Remove-Item "env:$n" -ErrorAction SilentlyContinue }
Set-Location "$env:USERPROFILE\source\CV\claude-academy\ClaudeApiKurzus"
$claude = "$env:USERPROFILE\.local\bin\claude.exe"
$tools = "mcp__documents__read_doc_contents,mcp__documents__edit_document"

function Invoke-Case([string]$title, [string]$prompt) {
    Write-Output "=== $title"
    Write-Output "> $prompt"
    $lines = & $claude -p $prompt --model claude-haiku-5-5 --allowedTools $tools --output-format stream-json --verbose
    foreach ($line in $lines) {
        try { $evt = $line | ConvertFrom-Json } catch { continue }
        if ($evt.type -eq 'system' -and $evt.subtype -eq 'init') {
            $mcp = ($evt.mcp_servers | Where-Object { $_.name -eq 'documents' } | ForEach-Object { "$($_.name)=$($_.status)" })
            $docTools = ($evt.tools | Where-Object { $_ -like 'mcp__documents__*' }) -join ', '
            $docCommands = ($evt.slash_commands | Where-Object { $_ -like '*documents*' }) -join ', '
            Write-Output "   [init: $mcp; eszközök: $docTools; parancsok: $docCommands]"
        }
        elseif ($evt.type -eq 'assistant') {
            foreach ($block in $evt.message.content) {
                if ($block.type -eq 'tool_use') { Write-Output "   [tool_use: $($block.name) $($block.input | ConvertTo-Json -Compress)]" }
            }
        }
        elseif ($evt.type -eq 'user') {
            foreach ($block in $evt.message.content) {
                if ($block.type -eq 'tool_result') {
                    $text = if ($block.content -is [string]) { $block.content } else { ($block.content | ForEach-Object text) -join ' ' }
                    Write-Output "   [tool_result$(if ($block.is_error) { ' HIBA' }): $text]"
                }
            }
        }
        elseif ($evt.type -eq 'result') {
            Write-Output ""
            Write-Output $evt.result
            Write-Output "   [eredmény: $($evt.subtype), $($evt.num_turns) kör, $([math]::Round($evt.duration_ms / 1000)) s, listaár: $([math]::Round($evt.total_cost_usd, 4)) USD]"
        }
    }
    Write-Output ""
}

Invoke-Case "Eszköz" "What does the report.pdf document say? Answer in one sentence."
Invoke-Case "Erőforrás-említés" "@documents:docs://documents/plan.md Summarize this document in one sentence."
Invoke-Case "Prompt slash-parancsként" "/mcp__documents__format spec.txt"
