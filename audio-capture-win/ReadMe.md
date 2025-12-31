## 注意点

・WASAPIループバックキャプチャはアプリ起動時の音声出力デバイスを規定とします。　　
アプリ起動後に音声出力方法を変更した場合、キャプチャできませんのでアプリを再起動してください。

## WebSocketインターフェース

### 接続先

- WebSocket: `ws://localhost:{port}/`
- ヘルスチェック: `http://localhost:{port}/health`

`{port}` の既定値は `8787` です。UIで変更できます。

### 送信頻度

UIの「送信頻度」で `10 / 20 / 30 fps` を選択できます。選択値がサーバ側の送信間隔に反映されます。

### 送信ペイロード

JSON形式で以下を送信します（camelCase）。

- `low`/`mid`/`high`: 低域・中域・高域の正規化レベル（0-1）
- `volume`: 全体音量（RMS, 0-1）
- `lowRatio`/`midRatio`/`highRatio`: 低域・中域・高域の相対比（合計が1になる比率, 0-1）
- `multiBandEnergies`: 複数バンドエネルギー（6分割の平均, 0-1）
- `peakRmsDiff`: ピーク値とRMSの差分（0-1）
- `crestFactor`: クレストファクター（peak / rms）
- `shortTermDynamicRange`: 短期ダイナミックレンジ（直近約1秒のRMS変動幅, 0-1）
- `spectralCentroid`: スペクトル重心（明るさの指標, 0-1）
- `spectralBandwidth`: スペクトル帯域幅（音の広がり, 0-1）
- `spectralRolloff`: スペクトルロールオフ（総エネルギーの85%に到達する周波数, 0-1）
- `spectralFlatness`: スペクトルフラットネス（幾何平均 / 算術平均, 0-1）
- `spectralFlux`: スペクトルフラックス（フレーム間の変化量, 0-1）
- `transientStrength`: オンセット/トランジェント強度（高域寄りの変化量, 0-1）
- `zeroCrossingRate`: ゼロ交差率（サンプル間の符号変化割合, 0-1）
- `noiseFloor`: ノイズフロア（直近のRMS最小値, 0-1）
- `energyEnvelope`: 累積エネルギー/エンベロープ（長期RMS平均, 0-1）
- `bpm`: 推定BPM（60-200目安, 0は未推定/無効）
- `beatPhase`: 拍位置（0-1, 0が拍頭）
- `spectrum`: スペクトル配列（0-1）
- `sampleRate`: サンプルレート
- `ts`: 取得時刻（Unix ms）
- `render.mode`: 描画モード（`auto` / `manual`）

例:

```json
{
  "low": 0.12,
  "mid": 0.08,
  "high": 0.03,
  "volume": 0.11,
  "peakRmsDiff": 0.04,
  "crestFactor": 1.35,
  "shortTermDynamicRange": 0.09,
  "spectralCentroid": 0.42,
  "spectralBandwidth": 0.31,
  "spectralRolloff": 0.58,
  "spectralFlatness": 0.12,
  "spectralFlux": 0.07,
  "transientStrength": 0.05,
  "zeroCrossingRate": 0.18,
  "noiseFloor": 0.02,
  "energyEnvelope": 0.08,
  "lowRatio": 0.34,
  "multiBandEnergies": [0.12, 0.08, 0.05, 0.07, 0.09, 0.03],
  "midRatio": 0.46,
  "highRatio": 0.20,
  "bpm": 128.4,
  "beatPhase": 0.12,
  "spectrum": [0.01, 0.02, 0.05],
  "sampleRate": 48000,
  "ts": 1735632000000,
  "render": { "mode": "auto" }
}
```

キャプチャ未開始や初期化直後は、`low`/`mid`/`high`/`volume`/`peakRmsDiff`/`crestFactor`/`shortTermDynamicRange`/`spectralCentroid`/`spectralBandwidth`/`spectralRolloff`/`spectralFlatness`/`spectralFlux`/`transientStrength`/`zeroCrossingRate`/`noiseFloor`/`energyEnvelope`/`lowRatio`/`midRatio`/`highRatio`/`multiBandEnergies`/`bpm`/`beatPhase` が `0`、`spectrum` が空配列になる場合があります。

スペクトルフラットネス/スペクトルフラックス/オンセット-トランジェント/ゼロ交差率/ノイズフロア/累積エネルギー・エンベロープ/BPM・拍位置はUIのチェックボックスで解析のON/OFFができます。OFFの間は値が `0` になります。バンド比率と複数バンドエネルギーは常時計算されます。
