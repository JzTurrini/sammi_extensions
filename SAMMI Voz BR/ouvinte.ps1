# Substitui só o reconhecedor do SAMMI Voice: usa o motor pt-BR (Microsoft.Speech 11), que o app oficial não suporta.
# -Servico: usado pelo Sammi Bridge Evolution; não pergunta nada e encerra quando o launcher fecha a entrada padrão.
# -Teste <arquivo.wav>: reconhece o áudio do arquivo e só mostra o resultado, sem enviar nada ao SAMMI.
param([int]$Confianca = 60, [string]$Teste, [string[]]$Frases, [string]$Microfone, [switch]$TrocarMicrofone, [switch]$Servico)
$ErrorActionPreference = 'Stop'
if ($Servico) {
    [Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
    # A pasta do launcher tem o System.dll do .NET 10, que o Add-Type usaria no lugar do certo
    [Environment]::CurrentDirectory = $PSScriptRoot
}
trap { if ($Servico) { [Console]::WriteLine("Erro: $_"); exit 1 }; break }
$sammi = Split-Path $PSScriptRoot
Add-Type -Path 'C:\Program Files\Microsoft SDKs\Speech\v11.0\Assembly\Microsoft.Speech.dll'

# Frases: gatilhos "SAMMI Voice" (tipo 29) dos decks não criptografados + frases.txt (para decks criptografados)
$arquivos = "$sammi\json\decks_data.json", "$PSScriptRoot\frases.txt"
function Get-Versao { ($arquivos | ForEach-Object { [IO.File]::GetLastWriteTimeUtc($_).Ticks }) -join ',' }
function Get-Frases {
    $f = $Frases
    if (-not $f) {
        $decks = (Get-Content $arquivos[0] -Raw -Encoding UTF8 | ConvertFrom-Json).default
        $mapa = @{} # frase -> botões que a usam, para o log
        $f = @(foreach ($deck in $decks | Where-Object { $_ -isnot [string] }) { foreach ($botao in $deck.button_list) {
            foreach ($gatilho in $botao.triggers | Where-Object { $_.trg -eq 29 -and $_.message }) {
                $frase = $gatilho.message.Trim()
                $nome = "$($botao.text)".Trim() -replace '\s+', ' '
                $mapa[$frase] += @(@{ deck = $deck.unique_id; nome = "$($deck.deck_name) / $(if ($nome) { $nome } else { $botao.button_id })" })
                $frase
            }
        } })
        $script:botoes = $mapa
        $f += @(Get-Content $arquivos[1] -Encoding UTF8)
    }
    $f | Where-Object { $_ -and $_.Trim() -and $_ -notmatch '^#|\*' } | ForEach-Object { $_.Trim() } | Select-Object -Unique
}
$versao = Get-Versao
$lista = @(Get-Frases)
if (-not $lista -and -not $Servico) {
    Write-Host 'Nenhuma frase encontrada. Crie no SAMMI um botão com o gatilho "SAMMI Voice", salve e abra de novo.' -ForegroundColor Yellow
    exit 1
}

$cfg = @{ ipv4 = '127.0.0.1'; port = '9450'; pw = '' }
$ini = "$sammi\SAMMI Voice\SAMMI_Voice_Settings.ini"
if (Test-Path $ini) { Get-Content $ini -Encoding UTF8 | ForEach-Object { if ($_ -match '^(ipv4|port|pw)="?(.*?)"?$') { $cfg[$Matches[1]] = $Matches[2] } } }
$cabecalho = @{}; if ($cfg.pw) { $cabecalho.Authorization = $cfg.pw }

[Net.ServicePointManager]::Expect100Continue = $false # o servidor do SAMMI derruba a conexão sem isto
function Send-Sammi($comando) {
    $json = @{ trigger = 'SAMMI Voice 65479873'; command = $comando; version = 1.0 } | ConvertTo-Json -Compress
    Invoke-RestMethod "http://$($cfg.ipv4):$($cfg.port)/webhook" -Method Post -ContentType 'application/json' `
        -Headers $cabecalho -Body ([Text.Encoding]::UTF8.GetBytes($json)) -TimeoutSec 5
}

$motor = New-Object Microsoft.Speech.Recognition.SpeechRecognitionEngine 'SR_MS_pt-BR_TELE_11.0'
function Set-Frases($lista) {
    $motor.UnloadAllGrammars()
    if (-not $lista) { return }
    $gb = New-Object Microsoft.Speech.Recognition.GrammarBuilder
    $gb.Culture = $motor.RecognizerInfo.Culture
    $gb.Append((New-Object Microsoft.Speech.Recognition.Choices (, [string[]]$lista)))
    $motor.LoadGrammar((New-Object Microsoft.Speech.Recognition.Grammar $gb))
}
Set-Frases $lista
# Fala que não combinou com nada: Recognize() só devolve nulo, o detalhe vem por este evento
Register-ObjectEvent $motor SpeechRecognitionRejected -SourceIdentifier rejeitada

Add-Type -TypeDefinition (Get-Content "$PSScriptRoot\microfone.cs" -Raw -Encoding UTF8)
$formato = New-Object Microsoft.Speech.AudioFormat.SpeechAudioFormatInfo 16000, 'Sixteen', 'Mono'
$escuta = New-Object Escuta ([bool]$Servico)
# Analisa uma fala já separada; devolve o que combinou e o que foi rejeitado
function Read-Fala($fala) {
    $motor.SetInputToAudioStream((New-Object IO.MemoryStream (, $fala.Audio)), $formato)
    try { while ($true) {
        $r = $motor.Recognize([TimeSpan]::FromSeconds(2))
        foreach ($evento in @(Get-Event -SourceIdentifier rejeitada -ErrorAction SilentlyContinue)) {
            Remove-Event -EventIdentifier $evento.EventIdentifier
            $x = $evento.SourceEventArgs.Result
            if ($x.Text) { @{ texto = $x.Text; pct = [int]($x.Confidence * 100); combinou = $false } }
        }
        if ($r) { @{ texto = $r.Text; pct = [int]($r.Confidence * 100); combinou = $true } }
    } } catch [InvalidOperationException] { } # fim do áudio desta fala
}

if ($Teste) {
    $arquivo = [IO.File]::OpenRead($Teste); $arquivo.Position = 44
    $escuta.Iniciar($arquivo)
    while (($fala = $escuta.Proxima(5000)) -or -not $escuta.Parou) {
        if ($fala) { Read-Fala $fala | Where-Object { $_.combinou } | ForEach-Object { '{0}|{1}|{2:N1}' -f $_.texto, $_.pct, $fala.Fim } }
    }
    $motor.Dispose(); exit
}

if ((Send-Sammi 'SAMMI Voice Handshake 65479873').data -ne 'ok') { throw 'O SAMMI recusou a conexão. Confira a senha da API local.' }

# O microfone escolhido fica salvo em microfone.txt; pergunta de novo se ele não estiver conectado
$salvo = "$PSScriptRoot\microfone.txt"
$mics = [Microfone]::Listar()
if (-not $Microfone -and -not $TrocarMicrofone -and (Test-Path $salvo)) { $Microfone = (Get-Content $salvo -Raw -Encoding UTF8).Trim() }
$id = [array]::IndexOf($mics, $Microfone)
if ($id -lt 0 -and $Servico) { throw $(if ($Microfone) { "microfone '$Microfone' não conectado" } else { 'escolha um microfone' }) }
if ($id -lt 0) {
    if ($Microfone) { Write-Host "O microfone '$Microfone' não está conectado." -ForegroundColor Yellow }
    for ($i = 0; $i -lt $mics.Count; $i++) { "  $($i + 1). $($mics[$i])" }
    do { $n = (Read-Host 'Digite o número do microfone') -as [int] } until ($n -ge 1 -and $n -le $mics.Count)
    $id = $n - 1
    Set-Content $salvo $mics[$id] -Encoding UTF8
}
$entrada = New-Object Microfone $id
function Write-Log($frase, $pct, $resultado, $erro) {
    if (-not $Servico) {
        $fim = switch ($resultado) { sent { '' } low { '  (ignorado)' } none { '  (não combinou)' } error { "  falha ao enviar ao SAMMI: $erro" } }
        Write-Host ('{0:HH:mm:ss}  {1}  {2}%{3}' -f (Get-Date), $frase, $pct, $fim); return
    }
    $nomes = @(if ($resultado -eq 'sent' -and $botoes) { foreach ($b in $botoes[$frase]) {
        $ligado = try { (Invoke-RestMethod "http://$($cfg.ipv4):$($cfg.port)/api?request=getDeckStatus&deckID=$($b.deck)" -Headers $cabecalho -TimeoutSec 2).data } catch { 1 }
        $b.nome + $(if ($ligado -eq 0) { ' (deck desligado)' })
    } })
    [Console]::WriteLine((@{ action = 'voiceLog'; time = (Get-Date -Format HH:mm:ss); phrase = $frase; confidence = $pct; minimum = $Confianca
        result = $resultado; buttons = $nomes; error = "$erro" } | ConvertTo-Json -Compress))
}
function Show-Estado {
    if ($Servico) { [Console]::WriteLine("Ouvindo $($lista.Count) frase(s)"); return }
    Write-Host "Ouvindo: $($mics[$id]) (confiança mínima $Confianca%). Feche esta janela para parar.`n" -ForegroundColor Green
    $lista | ForEach-Object { Write-Host "  - $_" }
}
Show-Estado
if ($Servico) { $escuta.OuvirComandos((New-Object IO.StreamReader ([Console]::OpenStandardInput()))) }
$escuta.Iniciar($entrada)
try { while (-not $escuta.Encerrar) {
    if ((Get-Versao) -ne $versao) { # o SAMMI salvou os decks
        try {
            $nova = Get-Versao; $f = @(Get-Frases); $versao = $nova
            if (($f -join "`n") -cne ($lista -join "`n")) { $lista = $f; Set-Frases $lista; Show-Estado }
        } catch { } # arquivo ainda sendo gravado: tenta na próxima volta
    }
    $fala = $escuta.Proxima(500)
    if (-not $fala) { if ($escuta.Parou -and -not $escuta.Encerrar) { throw 'o microfone parou de enviar áudio' }; continue }
    if (-not $lista) { continue }
    foreach ($x in @(Read-Fala $fala)) {
        if ($fala.Geracao -ne $escuta.Geracao) { break } # a fila foi limpa durante a análise
        if (-not $x.combinou) { Write-Log $x.texto $x.pct 'none'; continue }
        if ($x.pct -lt $Confianca) { Write-Log $x.texto $x.pct 'low'; continue }
        $erro = $null
        try { [void](Send-Sammi $x.texto) } catch { $erro = $_ }
        Write-Log $x.texto $x.pct $(if ($erro) { 'error' } else { 'sent' }) $erro
    }
} } finally { $entrada.Dispose(); $motor.Dispose() }
