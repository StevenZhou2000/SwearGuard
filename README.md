# 别骂了（SwearGuard）

中文语音脏话提醒器：本地监听麦克风，检测到脏话时用“大肥鱼 / 哦鲸鲸”同款萌系语音提醒你，支持 Windows 托盘常驻、全局热键、自定义词库和提醒语。所有识别都在本地完成，不上传录音。

![界面截图](docs/screenshot.png)

## 功能

- **实时监听**：本地语音识别 + VAD 端点检测，检测到脏话时语音播报提醒。
- **语音提醒**：预置 9 条“哦鲸鲸”风格提醒语（晓伊音色，语速 +10%，音调 +30Hz），可自定义。
- **双引擎**：
  - 默认开箱即用：**Whisper small**（CPU，无需显卡）。
  - 更高准确率：**Qwen3-ASR 1.7B**（本地 GPU 运行，支持普通话口音与中文方言；一键安装脚本自动接入）。
- **桌面体验**：深色界面、关闭最小化到托盘、托盘双击恢复、单实例运行。
- **全局热键**：`Ctrl + Alt + S` 开始 / 暂停监听。
- **可配置**：冷却时间、语音开关、开机自启、词库、提醒语、语速、文本测试、试听提醒、引擎状态显示。
- **本地离线**：数据、词库、模型都放在程序目录，录音不上传。

## 直接使用

### 方式一：下载即用（Whisper 版，推荐先试）

1. 打开本项目的 **Releases** 页面，下载最新版本的 `SwearGuard-v1.0.0-win-x64.zip`。
2. 解压到任意目录（建议 `D:\SwearGuard` 这类全英文路径），不要只复制 exe 单独运行。
3. 双击 `别骂了.exe`。首次启动会加载本地 Whisper small 模型，稍等片刻即可开始监听。
4. 默认监听系统默认麦克风；在 Windows 声音设置里确认输入设备正确。

> 这个压缩包内置嵌入式 Python、Whisper 运行依赖和 `faster-whisper-small` 模型，Windows 10/11 x64 解压即可运行，不需要安装 Python，也不需要联网。

### 方式二：一键启用更准的 Qwen3-ASR（需要 NVIDIA 显卡）

解压后的目录中双击 **`安装千问语音识别.bat`**（或 `install-qwen.bat`），脚本会自动完成：

- 下载 PyTorch 2.8.0 + CUDA 12.8 与 torchaudio（上海交大镜像，多线程、断点续传）。
- 从上海交大 PyPI 镜像安装 `transformers 4.57.6` 等 Qwen3-ASR 依赖。
- 从 ModelScope 下载 `Qwen/Qwen3-ASR-1.7B` 模型（约 4.7 GB，带 SHA256 校验）。
- 复制已适配的 `qwen_asr` 推理包，并用测试音频自检。

要求：Windows 10/11 x64、NVIDIA 显卡（建议显存 6GB 以上，模型权重约 4.4GB）、目标磁盘至少 **18 GB 可用空间**、安装时联网。安装完成后重新打开 `别骂了.exe`，程序会自动优先使用 Qwen3-ASR；Qwen 异常时自动回退到 Whisper。

安装期间可以断网重试：已经下载的文件会保留，重新双击脚本即可继续。安装日志在 `asr\install.log`，识别引擎错误日志在 `data\asr.log`。

> 没有 NVIDIA 显卡？不用安装 Qwen，方式一的 Whisper 版即可正常使用；安装脚本检测不到 NVIDIA 显卡也会提示并停止下载。

## 关于 Qwen 语音识别为什么不直接放进压缩包

完整的本地 Qwen3-ASR 环境大约是 **14 GB**：Qwen3-ASR-1.7B 模型约 4.7 GB，PyTorch CUDA 解压后约 7 GB，其余 Python 依赖约 1 GB，还有 Whisper 回退环境。GitHub Release 单个发布文件上限为 **2 GB**，无法直接附带完整的模型和 CUDA 依赖。

因此本项目的发布方案是：

- **主压缩包**：包含程序、嵌入式 Python、Whisper small 模型和回退依赖，下载解压即用（约 500～700 MB）。
- **`安装千问语音识别.bat`**：一键自动下载并安装 Qwen 环境，下载源和校验值都写在脚本 `tools/setup-qwen.ps1` 里，随时可查看。
- 也可以不发网络包，手动按下面的地址安装。

### Qwen 手动安装方法与地址

需要先把主压缩包解压，目录结构保持如下：

```text
SwearGuard/
├─ 别骂了.exe
├─ asr/
│  ├─ python/               嵌入式 Python 3.12（发布包内自带）
│  ├─ python312._pth
│  ├─ worker.py             Whisper 备用引擎
│  ├─ worker_qwen.py        Qwen 引擎
│  ├─ pydeps/               Whisper 依赖（发布包内自带）
│  └─ models/
│     └─ models--Systran--faster-whisper-small/
├─ tools/                   安装脚本工具
└─ 安装千问语音识别.bat
```

手动步骤（与一键脚本一致）：

1. **PyTorch 2.8.0 + CUDA 12.8（cp312，Windows x64）**
   - torch：<https://mirror.sjtu.edu.cn/pytorch-wheels/cu128/torch-2.8.0%2Bcu128-cp312-cp312-win_amd64.whl>
   - torchaudio：<https://mirror.sjtu.edu.cn/pytorch-wheels/cu128/torchaudio-2.8.0%2Bcu128-cp312-cp312-win_amd64.whl>
   - 官方首页：<https://pytorch.org/get-started/locally/>（选择 CUDA 12.8）
   - 用发布包里的 `asr\python\python.exe tools\run_pip.py install --no-deps --target asr\qwen_deps <两个 whl>` 安装。

2. **Python 依赖（上海交大 PyPI 镜像）**
   - 镜像地址：<https://mirror.sjtu.edu.cn/pypi/web/simple>
   - 关键包：`transformers==4.57.6`、`tokenizers==0.22.2`、`accelerate==1.12.0`、`librosa==1.0.1`、`soundfile==0.14.0`、`numpy==2.5.5`、`sounddevice==0.5.6`、`webrtcvad-wheels==2.0.14.post1` 以及 PyTorch 运行依赖（sympy、networkx、jinja2、filelock、fsspec、typing-extensions、mpmath、markupsafe）。
   - Qwen 官方包（推理代码）：<https://pypi.org/project/qwen-asr/>，项目源码：<https://github.com/QwenLM/Qwen3-ASR>。本项目已把 `qwen_asr 0.0.6` 适配版放在 `tools\qwen_asr_patch\qwen_asr`，把它复制到 `asr\qwen_deps\qwen_asr` 即可（去掉了本工具不需要的强制对齐器依赖）。

3. **模型 `Qwen/Qwen3-ASR-1.7B`（约 4.7 GB）**
   - ModelScope：<https://modelscope.cn/models/Qwen/Qwen3-ASR-1.7B>
   - Hugging Face：<https://huggingface.co/Qwen/Qwen3-ASR-1.7B>
   - 下载到 `asr\models\Qwen3-ASR-1.7B\`，包含：
     `model-00001-of-00002.safetensors`、`model-00002-of-00002.safetensors`、`model.safetensors.index.json`、`config.json`、`generation_config.json`、`tokenizer_config.json`、`vocab.json`、`merges.txt`、`preprocessor_config.json`、`chat_template.json`。
   - 单文件直链格式：`https://modelscope.cn/models/Qwen/Qwen3-ASR-1.7B/resolve/master/<文件名>`（需要代理时可在浏览器下载）。
   - 模型是 Apache-2.0 许可，详见原仓库。

4. **自检**：在程序目录运行

   ```powershell
   asr\python\python.exe asr\worker_qwen.py --model Qwen3-ASR-1.7B --models-dir asr\models --file tools\qwen_test.wav
   ```

   输出带有 `READY` 和 `TEXT` 即安装成功。重启 `别骂了.exe` 即可自动使用 Qwen。

## 使用说明

- 启动后自动监听默认麦克风，界面状态显示“正在监听麦克风…”。
- 关闭窗口默认最小化到系统托盘继续监听；双击托盘图标或再次打开快捷方式回到窗口。
- 全局热键：`Ctrl + Alt + S` 暂停 / 继续监听。
- 在“文字测试”框输入句子可以不用麦克风直接测试词库匹配与语音播报。
- 在“设置”里可修改冷却时间、语音开关、开机自启、词库和提醒语；“试听语音提醒”会播放一条随机提醒语。

### 识别引擎说明

- **Qwen3-ASR-1.7B**：本地 GPU 运行，1.7B，支持普通话、口音和中文方言，首次启动加载约 10～30 秒。判断是否可用会检查 `asr\qwen_deps` 中的 torch / transformers / qwen_asr 以及两个模型权重文件。
- **Whisper small**：本地 CPU 运行（faster-whisper，int8），不依赖显卡，速度较快；自动作为兜底引擎。
- 如果默认识别不到声音，先检查 Windows 默认输入设备；两个引擎的 stderr 日志会写入 `data\asr.log`（可能含识别出的口语原文，请注意隐私）。

## 数据与目录

```text
别骂了.exe                 程序
app.ico                    图标
README.txt                 随包说明
data/
  settings.ini             设置
  words.txt                脏话词库
  reminders.txt            提醒语
  voices/*.wav             预置萌系语音包
  log.txt                  提醒记录（仅本地）
  asr.log                  识别引擎日志（仅本地）
asr/
  python/                  嵌入式 Python 3.12
  pydeps/                  Whisper 依赖
  qwen_deps/               Qwen 依赖（安装后生成）
  models/
    Qwen3-ASR-1.7B/        Qwen 模型（安装后生成）
    models--Systran--faster-whisper-small/  Whisper 模型
  worker.py                Whisper 识别进程
  worker_qwen.py           Qwen 识别进程
tools/                     一键安装脚本与下载器
```

程序的所有路径都基于 `别骂了.exe` 所在目录；整个文件夹可以放到任意盘、任意目录，数据也保存在同一文件夹的 `data` 中。

## 从源码构建

需要 Windows 自带的 .NET Framework 4.x（`csc.exe` 与 `System.Speech.dll`）：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

生成 `bin\别骂了.exe`。源码在 `src\`，界面与语音提醒样式可通过编译常量调整。

## 隐私

- 语音识别、词库匹配和语音播报都在本机完成，不会把录音上传到网络。
- Qwen 一键安装仅下载依赖和模型，不收集任何使用数据。
- `log.txt` / `asr.log` 只保存在本地 `data\` 目录，发布压缩包不包含它们。

## 第三方组件与许可

- Qwen3-ASR：<https://github.com/QwenLM/Qwen3-ASR>（Apache-2.0）
- faster-whisper：<https://github.com/SYSTRAN/faster-whisper>（MIT）
- PyTorch：<https://pytorch.org/>（BSD-3-Clause）
- Edge TTS（制作提示语音时使用，运行时不依赖）：<https://github.com/rany2/edge-tts>
- 项目自身代码：MIT License（见 `LICENSE`）
