# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
<#
.SYNOPSIS
    Lists (and with -Apply drops) the leftover databases of the tests on a test PostgreSQL server.

.DESCRIPTION
    Only exact matches of the tests' own names are candidates; everything else is kept and listed:
      - ci_t_<kind>_<yyyyMMddHHmm UTC>_<8 hex>  (tests/Shared/TestPostgresDatabases.cs; the age comes from the name)
      - legacy names of older test code that the product can never create (the age comes from the database's PG_VERSION file):
        ci_env_<12 hex>, ci_test_<12 hex>, ci_upg_<12 hex>, ci_t_(dkmgmt|dkproj|dkomgmt|dkoproj|mgmt)_<8 hex>, contextindex_e2e_<8 hex>
    Names that a product project could also have (ci_<slug>_<10 hex>, e.g. the older ci_conn_/ci_kschema_ test names) are kept.
    A candidate younger than -Hours is kept too: a test process may be using it right now.
    Without -Apply nothing is changed.

.EXAMPLE
    pwsh scripts/dev/clean-test-postgres.ps1                       # list
    pwsh scripts/dev/clean-test-postgres.ps1 -Apply                # drop the candidates older than 6 h
    pwsh scripts/dev/clean-test-postgres.ps1 -Port 5432 -Hours 24
#>
param(
    [string]$HostName = '127.0.0.1',
    [int]$Port = 45433,
    [string]$User = 'postgres',
    [string]$Database = 'postgres',
    [double]$Hours = 6,
    [string]$Psql = '',
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'

$current = '^ci_t_[a-z]{1,12}_(?<created>[0-9]{12})_[0-9a-f]{8}$'
$legacy = @(
    '^ci_env_[0-9a-f]{12}$',
    '^ci_test_[0-9a-f]{12}$',
    '^ci_upg_[0-9a-f]{12}$',
    '^ci_t_(dkmgmt|dkproj|dkomgmt|dkoproj|mgmt)_[0-9a-f]{8}$',
    '^contextindex_e2e_[0-9a-f]{8}$'
)

if (-not $Psql) {
    $found = Get-Command psql -ErrorAction SilentlyContinue
    if ($found) { $Psql = $found.Source }
    else {
        $Psql = Get-ChildItem 'C:/Program Files/PostgreSQL/*/bin/psql.exe' -ErrorAction SilentlyContinue |
            Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $Psql) { throw 'psql was not found; pass -Psql <path>.' }
}

function Invoke-Psql([string]$Sql) {
    $output = & $Psql -h $HostName -p $Port -U $User -d $Database -X -A -t -F '|' -v ON_ERROR_STOP=1 -c $Sql 2>&1
    if ($LASTEXITCODE -ne 0) { throw "psql failed: $output" }
    return @($output | Where-Object { $_ -is [string] -and $_.Length -gt 0 })
}

# The creation time of a database: its PG_VERSION file (written once by CREATE DATABASE). Missing argument = no error when a test drops the
# database meanwhile.
$rows = Invoke-Psql @"
SELECT datname, coalesce(to_char((pg_stat_file('base/' || oid || '/PG_VERSION', true)).modification AT TIME ZONE 'UTC',
       'YYYY-MM-DD"T"HH24:MI:SS'), '')
FROM pg_database WHERE NOT datistemplate AND datname <> 'postgres' ORDER BY datname
"@

$now = [DateTime]::UtcNow
$cutoff = $now.AddHours(-$Hours)
$drop = [System.Collections.Generic.List[string]]::new()
$young = [System.Collections.Generic.List[string]]::new()
$keep = [System.Collections.Generic.List[string]]::new()
foreach ($row in $rows) {
    $name, $stat = $row.Split('|', 2)
    $created = $null
    if ($name -cmatch $current) {
        $created = [DateTime]::ParseExact($Matches.created, 'yyyyMMddHHmm', [Globalization.CultureInfo]::InvariantCulture,
            [Globalization.DateTimeStyles]'AssumeUniversal, AdjustToUniversal')
    } elseif ($legacy | Where-Object { $name -cmatch $_ }) {
        if ($stat) {
            $created = [DateTime]::ParseExact($stat, 'yyyy-MM-ddTHH:mm:ss', [Globalization.CultureInfo]::InvariantCulture,
                [Globalization.DateTimeStyles]'AssumeUniversal, AdjustToUniversal')
        } else {
            $keep.Add("$name (test name, age unknown)")
            continue
        }
    } else {
        $keep.Add($name)
        continue
    }
    if ($created -lt $cutoff) { $drop.Add($name) } else { $young.Add($name) }
}

Write-Host "Server ${HostName}:$Port, $($rows.Count) database(s) (without postgres and the templates)."
Write-Host "Leftover test databases older than $Hours h: $($drop.Count)"
$drop | ForEach-Object { Write-Host "  $_" }
Write-Host "Test databases younger than $Hours h (kept, may be in use): $($young.Count)"
$young | ForEach-Object { Write-Host "  $_" }
Write-Host "Other databases (kept): $($keep.Count)"
$keep | ForEach-Object { Write-Host "  $_" }

if (-not $Apply) {
    Write-Host 'Dry run: nothing dropped (add -Apply to drop the leftovers listed above).'
    exit 0
}
$failed = 0
foreach ($name in $drop) {
    # The name matched one of the patterns above (letters, digits, underscores only), so quoting it is safe.
    try {
        Invoke-Psql "DROP DATABASE IF EXISTS `"$name`" WITH (FORCE)" | Out-Null
        Write-Host "Dropped $name"
    } catch {
        $failed++
        Write-Warning "Could not drop ${name}: $($_.Exception.Message)"
    }
}
Write-Host "Dropped $($drop.Count - $failed) of $($drop.Count) leftover test database(s)."
if ($failed -gt 0) { exit 1 }
