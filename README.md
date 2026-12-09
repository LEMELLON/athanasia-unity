# ATHANASIA: Ang Hiwaga ng Diwa (Unity 6000.6.11f1)

1:1 Warm Editorial Dark Basalt UI Toolkit port of ATHANASIA with batched 2D URP board rendering (`EditorialDarkVector` default + `PaintedParchment` skin toggle), Pure UITK physical cards, full Map Editor, offline Bots / Pass-and-Play, and PC ↔ Mobile crossplay over WebSocket.

## Teammate Setup

1. **Prerequisites**
   - **Unity `6000.6.11f1`** (via Unity Hub, with **Android Build Support** if building mobile APKs)
   - **Git + Git LFS** (`git lfs install`)
2. **Clone & Open**
   ```bash
   git lfs install
   git clone https://github.com/LEMELLON/athanasia-unity.git
   ```
   - Open the cloned folder in Unity Hub (`Library/` rebuilds automatically on first open in ~30s).
   - Open `Assets/Scenes/Main.unity` and press **Play (`Ctrl + P`)**.
3. **PC ↔ Mobile Crossplay Server**
   - Start the WebSocket room server from `athanasia-demo-app-v2`:
     ```bash
     npm run dev
     ```
   - In Unity's **Room Hub → Join Match (Online WS)** or **Host Match → Create Room**, enter `http://localhost:3000` (PC) or `http://<YOUR_PC_LAN_IP>:3000` (Mobile on same Wi-Fi).
4. **Headless Core Tests (0.3s, no Unity required)**
   ```bash
   dotnet test Tools/Athanasia.Core.Tests/Athanasia.Core.Tests.csproj
   ```

## Collaboration Rules (Avoid Scene Conflicts)
- Never commit `Library/`, `Temp/`, `UserSettings/`, or `*.csproj`/`*.slnx`.
- Always commit `.meta` files alongside any new asset/script.
- Work on feature branches (`git checkout -b feat/my-feature`) and keep scene changes in `Main.unity` coordinated.
