别骂了 - 中文语音脏话提醒器
================================

一、怎么用
1. 把整个文件夹解压到任意目录（建议全英文路径，例如 D:\SwearGuard），不要只复制 exe 单独运行。
2. 双击“别骂了.exe”。程序会自动开始监听麦克风（显示“正在监听麦克风…”）。
3. 对着麦克风说话，识别到脏话时会用萌系女声语音提醒你（“哦鲸鲸～文明一点嘛，消消气。”等）。
4. 全局热键 Ctrl + Alt + S：开始 / 暂停监听。
5. 点击窗口右上角关闭按钮，默认会最小化到系统托盘继续监听；双击托盘图标或再次打开程序即可回到主界面。
6. 可以在“设置”里修改冷却时间、语音开关、开机自启、词库和提醒语；在“文字测试”框输入一句话可测试检测效果；“试听语音提醒”可试听当前提醒语。

二、语音识别引擎
- 开箱即用：本地 Whisper small（faster-whisper，CPU 运行，int8）。不需要显卡，不需要联网，解压即可使用。
- 更高准确率：本地 Qwen3-ASR 1.7B（NVIDIA GPU 运行，支持普通话、口音和中文方言）。
  - 本压缩包不会直接附带 Qwen 环境：Qwen 模型 + PyTorch CUDA 依赖约 14 GB，超过 GitHub Release 单文件 2 GB 限制。
  - 在程序目录双击“安装千问语音识别.bat”（或 install-qwen.bat），脚本会自动下载依赖和模型并完成配置：
    * PyTorch 2.8.0 + CUDA 12.8 与 torchaudio（镜像：mirror.sjtu.edu.cn/pytorch-wheels/cu128/）
    * Python 依赖：transformers 4.57.6、accelerate 1.12.0 等（镜像：mirror.sjtu.edu.cn/pypi/web/simple）
    * 模型 Qwen/Qwen3-ASR-1.7B（ModelScope：modelscope.cn/models/Qwen/Qwen3-ASR-1.7B，Hugging Face：huggingface.co/Qwen/Qwen3-ASR-1.7B）
  - 要求：Windows 10/11 x64、NVIDIA 显卡（建议显存 6GB 以上）、目标磁盘至少 18GB 可用空间、安装时联网。
  - 安装可以断点续传：中途失败或断网后重新双击脚本即可继续；日志在 asr\install.log。
  - 安装完成后重新打开“别骂了.exe”，会自动优先使用 Qwen3-ASR；Qwen 异常时自动回退到 Whisper。
- 手动安装方法、依赖清单和下载地址见仓库 README.md 的“Qwen 手动安装方法与地址”一节。

三、提示语音
- 预置的萌系语音为“哦鲸鲸”风格（晓伊音色，语速 +10%，音调 +30Hz），保存在 data\voices。
- 如果修改了提醒语，而新提醒语还没有对应的语音包，会自动回退到系统备用语音。

四、文件位置
别骂了.exe       主程序
app.ico          程序图标
README.txt       本说明
data\settings.ini    设置
data\words.txt       脏话词库
data\reminders.txt   提醒语
data\voices\         萌系语音包
data\log.txt         提醒记录（仅本地）
data\asr.log         识别引擎日志（仅本地）
asr\                 语音识别引擎（Python、依赖与模型）
  ├─ python\         嵌入式 Python 3.12
  ├─ pydeps\         Whisper 依赖
  ├─ qwen_deps\      Qwen 依赖（安装千问后生成）
  ├─ models\         Whisper / Qwen 模型
  ├─ worker.py       Whisper 识别进程
  └─ worker_qwen.py  Qwen 识别进程
tools\               一键安装脚本、下载器和依赖镜像配置

五、隐私与离线
- 语音识别、词库匹配和语音播报都在本机完成，不上传录音。
- 所有数据和模型都在程序目录内，可整个文件夹移动或删除。
- 安装千问时只从镜像下载依赖和模型，不收集使用数据。

六、常见问题
- 识别不到声音：检查 Windows 声音设置中的默认输入设备；查看 data\asr.log。
- 一直显示“正在加载语音识别模型…”：Qwen 首次加载需要 10～30 秒；显存不足或 CUDA 不可用会自动回退 Whisper。
- 启动报识别引擎错误：确认整个发布包已完整解压；若缺少 Qwen 环境，程序应自动使用 Whisper。
- 想要更高识别准确率但没有 NVIDIA 显卡：可考虑换有 NVIDIA 显卡的电脑安装 Qwen 版，或使用云端识别方案（本项目默认完全本地）。
