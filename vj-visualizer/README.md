# VJTool

ブラウザ（WebGL）で映像を描画し、音解析は WebSocket で受け取ったデータから入力します。

## 起動（ブラウザ / Visualizer）

```bash
npm ci
npm run dev
```

Viteが出力するURL（例: `http://localhost:5173`）を開きます。

- ブラウザは起動時に `ws://localhost:8787` へ自動接続します。送信側を先に起動してください。
- `G` キーでデバッグ表示（接続先と帯域メーター）を切り替えられます。

## 起動（Windows / Audio Capture）

Windowsで「いま再生している出力デバイスの音」をWASAPI Loopbackで取得し、`ws://localhost:8787` に `low/mid/high` と `spectrum` を配信します。

```bash
dotnet run --project tools/audio-capture-ws/AudioCaptureWs.csproj
```

起動後、ブラウザは `ws://localhost:8787` へ自動で接続します。

### 代替（非Windows / ダミー配信）

Windows以外や、音キャプチャ未検証時はダミーのWebSocket配信を使えます。

```bash
dotnet run --project tools/ws-dummy/WsDummy.csproj
```

## 送信ペイロード（WebSocket）

ブラウザは以下のいずれかを受け取れる想定です。

- `{ "low": 0..1, "mid": 0..1, "high": 0..1 }`
- `{ "bands": [low, mid, high] }`
- `{ "spectrum": [0..1, ...] }`（長さは任意）
