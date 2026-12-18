# SwearGuard Qwen3-ASR one-click installer
# Installs Python dependencies and the Qwen3-ASR-1.7B model into <app>\asr
param(
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$toolsDir = $PSScriptRoot
$root = Split-Path -Parent $toolsDir
$asr = Join-Path $root 'asr'
$python = Join-Path $asr 'python\python.exe'
$runPip = Join-Path $toolsDir 'run_pip.py'
$downloader = Join-Path $toolsDir 'fast_download.py'
$deps = Join-Path $asr 'qwen_deps'
$models = Join-Path $asr 'models'
$qwenModel = Join-Path $models 'Qwen3-ASR-1.7B'
$qwenPatch = Join-Path $toolsDir 'qwen_asr_patch\qwen_asr'
$testWav = Join-Path $toolsDir 'qwen_test.wav'

$pypi = 'https://mirror.sjtu.edu.cn/pypi/web/simple'
$torchUrl = 'https://mirror.sjtu.edu.cn/pytorch-wheels/cu128/torch-2.8.0%2Bcu128-cp312-cp312-win_amd64.whl'
$torchAudioUrl = 'https://mirror.sjtu.edu.cn/pytorch-wheels/cu128/torchaudio-2.8.0%2Bcu128-cp312-cp312-win_amd64.whl'

function Ensure-Dir([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) {
        New-Item -ItemType Directory -Path $Path -Force | Out-Null
    }
}

function Say([string]$Message) {
    Write-Host ''
    Write-Host ('[Qwen] ' + $Message) -ForegroundColor Cyan
}

function Invoke-Pip([string[]]$PipArgs) {
    $all = @($runPip) + $PipArgs
    & $python @all
    if ($LASTEXITCODE -ne 0) {
        throw ('pip 安装失败，退出码 ' + $LASTEXITCODE)
    }
}

function Download-File([string]$Url, [string]$OutPath, [string]$Sha256 = '', [int]$Connections = 16) {
    $dlArgs = @($downloader, '--url', $Url, '--out', $OutPath, '--connections', $Connections)
    if ($Sha256) { $dlArgs += @('--sha256', $Sha256) }
    & $python @dlArgs
    if ($LASTEXITCODE -ne 0) {
        throw ('下载失败：' + [System.IO.Path]::GetFileName($OutPath) + '（退出码 ' + $LASTEXITCODE + '）')
    }
}

$transcript = $null
try {
    Ensure-Dir $asr
    $logPath = Join-Path $asr 'install.log'
    try {
        Start-Transcript -Path $logPath -Append | Out-Null
        $transcript = $true
    } catch { }

    if (-not (Test-Path -LiteralPath $python)) {
        throw '找不到 asr\python\python.exe，请先完整解压发布包，不要单独运行本脚本。'
    }
    foreach ($bundle in @('pip_bundle', 'qwen_asr_patch')) {
        $bundleDir = Join-Path $toolsDir $bundle
        $bundleZip = Join-Path $toolsDir ($bundle + '.zip')
        if ((-not (Test-Path -LiteralPath $bundleDir)) -and (Test-Path -LiteralPath $bundleZip)) {
            Expand-Archive -LiteralPath $bundleZip -DestinationPath $toolsDir -Force
        }
    }
    if (-not (Test-Path -LiteralPath $runPip)) { throw '找不到 tools\run_pip.py，发布包不完整。' }
    if (-not (Test-Path -LiteralPath $downloader)) { throw '找不到 tools\fast_download.py，发布包不完整。' }
    if (-not (Test-Path -LiteralPath $qwenPatch)) { throw '找不到 tools\qwen_asr_patch\qwen_asr，发布包不完整。' }

    Ensure-Dir $deps
    Ensure-Dir $models
    Ensure-Dir $qwenModel
    Ensure-Dir (Join-Path $asr 'packages')
    Ensure-Dir (Join-Path $asr 'tmp')
    Ensure-Dir (Join-Path $asr 'pip_cache')
    Ensure-Dir (Join-Path $asr 'hf_home')

    $env:PYTHONIOENCODING = 'utf-8'
    $env:PYTHONUTF8 = '1'
    $env:PIP_CACHE_DIR = Join-Path $asr 'pip_cache'
    $env:TMP = Join-Path $asr 'tmp'
    $env:TEMP = Join-Path $asr 'tmp'
    $env:HF_HOME = Join-Path $asr 'hf_home'

    Say '检查 NVIDIA 显卡…'
    $gpu = @(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'NVIDIA' })
    if ($gpu.Count -eq 0 -and -not $Force) {
        throw '未检测到 NVIDIA 显卡。Qwen3-ASR 1.7B 使用 CUDA 运行，此包默认会使用 Whisper 备用引擎，建议直接使用，无需安装千问。'
    }
    if ($gpu.Count -gt 0) { Write-Host ('  检测到显卡：' + $gpu[0].Name) }

    try {
        $driveName = [System.IO.Path]::GetPathRoot($root).TrimEnd('\').TrimEnd(':')
        $freeGB = (Get-PSDrive -Name $driveName -ErrorAction Stop).Free / 1GB
        Write-Host ('  目标盘剩余空间：' + [Math]::Round($freeGB, 1) + ' GB')
        if ($freeGB -lt 18) {
            throw ('磁盘剩余空间不足（至少需要约 18 GB，当前 ' + [Math]::Round($freeGB, 1) + ' GB）。')
        }
    } catch [System.Management.Automation.DriveNotFoundException] { }

    $running = @(Get-Process -Name '别骂了' -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) {
        Say '检测到“别骂了”正在运行，先关闭程序再继续…'
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 800
    }

    $torchWhl = Join-Path $asr 'packages\torch-2.8.0+cu128-cp312-cp312-win_amd64.whl'
    $torchAudioWhl = Join-Path $asr 'packages\torchaudio-2.8.0+cu128-cp312-cp312-win_amd64.whl'

    if (-not (Test-Path -LiteralPath (Join-Path $deps 'torch\__init__.py'))) {
        Say '第 1/4 步：下载并安装 PyTorch CUDA 2.8.0（约 3.5 GB，使用多线程镜像下载，可断点续传）…'
        Download-File $torchUrl $torchWhl '' 16
        Say '下载另一个小包 torchaudio…'
        Download-File $torchAudioUrl $torchAudioWhl '' 16
        Say '解压安装 PyTorch 到 asr\qwen_deps（约 7 GB）…'
        Invoke-Pip @('install', '--no-deps', '--upgrade', '--no-cache-dir', '--no-warn-script-location', '--target', $deps, $torchWhl, $torchAudioWhl)
    } else {
        Say '第 1/4 步：PyTorch 已安装，跳过。'
    }

    if ((-not (Test-Path -LiteralPath (Join-Path $deps 'transformers\__init__.py'))) -or (-not (Test-Path -LiteralPath (Join-Path $deps 'cloudpickle\__init__.py'))) -or (-not (Test-Path -LiteralPath (Join-Path $deps 'narwhals\__init__.py')))) {
        Say '第 2/4 步：安装 Qwen3-ASR 运行所需的 Python 依赖（使用上海交大 PyPI 镜像）…'
        $packages = @(
            'sympy==1.14.0', 'networkx==3.7', 'jinja2==3.1.6', 'filelock==4.6.2', 'fsspec==2026.9.0',
            'typing_extensions==4.16.0', 'mpmath==1.3.0', 'markupsafe==3.0.4',
            'transformers==4.57.6', 'tokenizers==0.22.2', 'huggingface_hub==0.36.2', 'safetensors==0.8.0',
            'regex==2026.12.10', 'requests==2.34.2', 'tqdm==4.70.2', 'pyyaml==6.0.5', 'packaging==26.4',
            'certifi==2026.11.20', 'charset_normalizer==3.5.3', 'idna==3.22', 'urllib3==2.8.1',
            'numpy==2.5.5', 'scipy==1.18.1', 'joblib==1.6.0', 'cloudpickle==3.1.3', 'narwhals==2.31.0', 'threadpoolctl==3.8.0', 'scikit_learn==1.10.0',
            'llvmlite==0.50.0', 'numba==0.68.1', 'decorator==5.3.2', 'lazy_loader==0.6', 'msgpack==1.2.4',
            'pooch==1.9.0', 'soxr==1.2.0', 'platformdirs==4.16.0', 'colorama==0.4.6', 'six==1.17.0',
            'librosa==1.0.1', 'soundfile==0.14.0', 'cffi==2.1.1', 'pycparser==3.12',
            'psutil==7.2.2', 'accelerate==1.12.0', 'sounddevice==0.5.6', 'webrtcvad-wheels==2.0.14.post1'
        )
        $pipArgs = @('install', '--no-deps', '--no-cache-dir', '--no-warn-script-location', '--target', $deps,
            '--index-url', $pypi, '--trusted-host', 'mirror.sjtu.edu.cn') + $packages
        Invoke-Pip $pipArgs
    } else {
        Say '第 2/4 步：Python 依赖已安装，跳过。'
    }

    if (-not (Test-Path -LiteralPath (Join-Path $deps 'qwen_asr\__init__.py'))) {
        Say '复制已适配的 qwen_asr 推理包…'
        Ensure-Dir (Join-Path $deps 'qwen_asr')
        Copy-Item -Path (Join-Path $qwenPatch '*') -Destination (Join-Path $deps 'qwen_asr') -Recurse -Force -ErrorAction Stop
    }

    $modelFiles = @(
        @{Name='chat_template.json'; Sha='75a8cfca24f00de72d796fbfed6858fc9614ef3dabd8696684cc3bc03a9c58ff'},
        @{Name='config.json'; Sha='2e74a751548b8ad7d7526d29365ad8144c345d8b412b1152d25dc6698452712f'},
        @{Name='generation_config.json'; Sha='1da527824d81e07118facff437e03f2e24a23311e3bdeb2368973fe77e5f275c'},
        @{Name='merges.txt'; Sha='8831e4f1a044471340f7c0a83d7bd71306a5b867e95fd870f74d0c5308a904d5'},
        @{Name='model-00001-of-00002.safetensors'; Sha='a4cd1f1a04d90b757dc7f7dd26254e69a013b19e80efe590a83c6a3bde8608d6'},
        @{Name='model-00002-of-00002.safetensors'; Sha='6e0b9d9e09e2e0238e7ef3cc8a484ab387e91b90f1900bedf88bc92d7929ccfc'},
        @{Name='model.safetensors.index.json'; Sha='f994739fe38e5210b9e3e8ce6c6307315e2ceac3cb630e7b7414d69dce520f60'},
        @{Name='preprocessor_config.json'; Sha='45e120a4eda2c20c5d7f2ea9354e63536bf35e27aa573fb7cdf78017b378770d'},
        @{Name='tokenizer_config.json'; Sha='4942d005604266809309cabc9f4e9cb89ce855d59b14681fdc0e1cc62ea26c4c'},
        @{Name='vocab.json'; Sha='ca10d7e9fb3ed18575dd1e277a2579c16d108e32f27439684afa0e10b1440910'}
    )
    $modelBase = 'https://modelscope.cn/models/Qwen/Qwen3-ASR-1.7B/resolve/master/'
    Say '第 3/4 步：从 ModelScope 下载 Qwen3-ASR-1.7B 模型（约 4.7 GB，支持断点续传和 SHA256 校验）…'
    foreach ($f in $modelFiles) {
        $outFile = Join-Path $qwenModel $f.Name
        if ((Test-Path -LiteralPath $outFile) -and ((Get-Item -LiteralPath $outFile).Length -gt 0)) {
            Write-Host ('  已存在：' + $f.Name)
            continue
        }
        Write-Host ('  下载：' + $f.Name)
        Download-File ($modelBase + $f.Name) $outFile $f.Sha 12
    }

    Say '第 4/4 步：自检 Qwen3-ASR（加载模型并转写测试音频）…'
    $env:SWEAR_QWEN_DEPS = $deps
    $env:HF_HUB_OFFLINE = '1'
    $env:TRANSFORMERS_OFFLINE = '1'
    $env:TOKENIZERS_PARALLELISM = 'false'
    $worker = Join-Path $asr 'worker_qwen.py'
    $out = & $python $worker --model 'Qwen3-ASR-1.7B' --models-dir $models --file $testWav
    $code = $LASTEXITCODE
    $text = ($out | Out-String)
    Write-Host $text
    if ($code -ne 0 -or $text -notmatch 'TEXT') {
        throw 'Qwen3-ASR 自检失败，请查看上方输出或 asr\install.log。'
    }
    Set-Content -LiteralPath (Join-Path $asr 'qwen_ready.txt') -Value (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') -Encoding ASCII

    try { Remove-Item -LiteralPath (Join-Path $asr 'packages') -Recurse -Force -ErrorAction SilentlyContinue } catch { }
    try { Remove-Item -LiteralPath (Join-Path $asr 'pip_cache') -Recurse -Force -ErrorAction SilentlyContinue } catch { }
    try { Remove-Item -LiteralPath (Join-Path $asr 'tmp') -Recurse -Force -ErrorAction SilentlyContinue } catch { }

    Say '安装完成！以后启动“别骂了.exe”会自动优先使用 Qwen3-ASR。'
    exit 0
}
catch {
    Write-Host ''
    Write-Host ('安装未完成：' + $_.Exception.Message) -ForegroundColor Red
    Write-Host '已经下载/安装的部分会保留，重新双击“安装千问语音识别.bat”可从断点继续。'
    exit 1
}
finally {
    if ($transcript) { try { Stop-Transcript | Out-Null } catch { } }
}
