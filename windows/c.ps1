# c - find a Claude Code session and resume it in this PowerShell window.
# install.sh puts this next to c.exe and loads it from your PowerShell profile.
# The search runs in WSL, with the same picker as there:
#
#   c parser        pick from sessions matching "parser" (opens it if only one matches)
#   c parser!       take the best match
#   c -l parser     just print the matches
#   c pins, c pin all, c restore, c unpin 2, c ?
#
# A session of Claude Code for Windows resumes right here. So does a WSL one,
# through wsl.exe. One that's already open switches to its tab instead.

function c {
    $settings = @{}
    $vars = @()
    foreach ($line in Get-Content -LiteralPath (Join-Path $PSScriptRoot 'c.ini')) {
        if ($line -match '^([a-z]+)=(.*)$') {
            if ($matches[1] -eq 'env') { $vars += $matches[2] } else { $settings[$matches[1]] = $matches[2] }
        }
    }
    $run = @('-d', $settings.distro, '-e')
    if ($vars.Count) { $run += @('env') + $vars }
    $run += $settings.script

    $words = @($args | ForEach-Object { "$_" })
    $listing = @($words | Where-Object { @('-l', '--list', '-h', '--help', '?') -contains $_ }).Count -gt 0
    if (($words.Count -and @('pin', 'unpin', 'pins', 'restore') -contains $words[0]) -or $listing) {
        & wsl.exe @run @words
        return
    }

    # The picker needs the terminal, so what to resume comes back in a file.
    $result = [IO.Path]::GetTempFileName()
    try {
        & wsl.exe @run --result $result @words
        $picked = Get-Content -LiteralPath $result -Raw -Encoding UTF8
    } finally {
        Remove-Item -LiteralPath $result -ErrorAction SilentlyContinue
    }
    if (-not $picked) { return }  # nothing picked, or it was open and its tab came to the front
    $kind, $dir, $id = $picked.Trim().Split("`t")
    if ($kind -eq 'windows') {
        if (-not (Test-Path -LiteralPath $dir)) {
            Write-Host "c: $dir no longer exists" -ForegroundColor Red
            return
        }
        Set-Location -LiteralPath $dir
        claude --resume $id
    } else {
        & wsl.exe -d $settings.distro --cd $dir -e $settings.shell -ic "claude --resume $id"
    }
}
