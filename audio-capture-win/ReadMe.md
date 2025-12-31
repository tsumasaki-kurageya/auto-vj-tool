## 注意点

・WASAPIループバックキャプチャはアプリ起動時の音声出力デバイスを規定とします。　　
アプリ起動後に音声出力方法を変更した場合、キャプチャできませんのでアプリを再起動してください。

## インストーラー作成（MSI）

WiX Toolset v4 を NuGet 経由で使用します。`dotnet` が利用できる前提です。

### 手順

1. PowerShell で次を実行します。

```powershell
.\scripts\build-installer.ps1
```

2. 生成物は `installer\output\audio-capture-ws.msi` です。

### 補足

- publish だけ実行したい場合は `.\scripts\publish.ps1` を使います。
- バージョン表記は `installer\audio-capture-ws.wixproj` の `AppVersion` を変更してください。
