using System.Runtime.InteropServices;
using NAudio.Dsp;
using NAudio.Wave;

namespace AudioCaptureWs;

/// <summary>
/// デスクトップ上のオーディオループバックを解析します。
/// </summary>
internal sealed class AudioLoopbackAnalyzer : IDisposable
{
    private readonly int _fftSize;
    private readonly int _fftM;
    private readonly float[] _window;
    private readonly float[] _samples;
    private readonly Complex[] _fftBuffer;
    private readonly int _spectrumBands;
    private readonly object _gate = new();

    private WasapiLoopbackCapture? _capture;
    private int _sampleRate;
    private int _channels;
    private int _writeIndex;
    private volatile AudioFrame? _latest;

    /// <summary>
    /// オーディオループバックの解析をサポートします。
    /// </summary>
    /// <param name="fftSize">FFT のサイズ。2 のべき乗を指定します（例: 1024, 2048）。</param>
    /// <param name="spectrumBands">スペクトルを分割するバンド数。</param>
    /// <exception cref="ArgumentOutOfRangeException"></exception>
    public AudioLoopbackAnalyzer(int fftSize = 2048, int spectrumBands = 128)
    {
        if (fftSize <= 0 || (fftSize & (fftSize - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fftSize), "FFT size must be a power of two.");
        }

        if (spectrumBands <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(spectrumBands));
        }

        _fftSize = fftSize;
        _fftM = (int)Math.Log2(fftSize);
        _spectrumBands = spectrumBands;
        _samples = new float[_fftSize];
        _fftBuffer = new Complex[_fftSize];
        _window = BuildHannWindow(_fftSize);
    }

    /// <summary>
    /// 収録が開始されているかどうかを返します。
    /// </summary>
    public bool IsRunning => _capture is not null;

    /// <summary>
    /// 解析を開始します。
    /// </summary>
    /// <exception cref="PlatformNotSupportedException"></exception>
    public void Start()
    {
        // OSがWindows以外の場合、起動エラーとする。
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("WASAPI loopback capture is only supported on Windows.");
        }

        lock (_gate)
        {
            if (_capture is not null) return;

            var capture = new WasapiLoopbackCapture();
            _sampleRate = capture.WaveFormat.SampleRate;
            _channels = Math.Max(1, capture.WaveFormat.Channels);
            _writeIndex = 0;

            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += OnRecordingStopped;
            capture.StartRecording();
            _capture = capture;
        }
    }

    /// <summary>
    /// 収録を停止してキャプチャを解放します。
    /// </summary>
    public void Stop()
    {
        lock (_gate)
        {
            if (_capture is null) return;
            _capture.DataAvailable -= OnDataAvailable;
            _capture.RecordingStopped -= OnRecordingStopped;
            _capture.StopRecording();
            _capture.Dispose();
            _capture = null;
        }

        _latest = null;
    }

    /// <summary>
    /// 最新の解析結果フレームを取得します。
    /// </summary>
    public AudioFrame? GetLatestFrame() => _latest;

    /// <summary>
    /// 収録データを受け取り、サンプルを解析バッファへ投入します。
    /// </summary>
    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0) return;
        if (_channels <= 0 || _sampleRate <= 0) return;

        // WasapiLoopbackCapture usually provides IEEE float samples, but handle PCM16 too.
        var bytes = e.Buffer.AsSpan(0, e.BytesRecorded);

        if (_capture?.WaveFormat.Encoding == WaveFormatEncoding.IeeeFloat &&
            _capture.WaveFormat.BitsPerSample == 32)
        {
            var floatSamples = MemoryMarshal.Cast<byte, float>(bytes);
            ProcessInterleaved(floatSamples);
            return;
        }

        if (_capture?.WaveFormat.Encoding == WaveFormatEncoding.Pcm &&
            _capture.WaveFormat.BitsPerSample == 16)
        {
            var pcm16 = MemoryMarshal.Cast<byte, short>(bytes);
            ProcessInterleaved(pcm16);
        }
    }

    /// <summary>
    /// 浮動小数点のインターリーブサンプルをモノラルに変換して処理します。
    /// </summary>
    private void ProcessInterleaved(ReadOnlySpan<float> interleaved)
    {
        var frames = interleaved.Length / _channels;
        for (var frameIndex = 0; frameIndex < frames; frameIndex += 1)
        {
            float mono = 0;
            var baseIndex = frameIndex * _channels;
            for (var channel = 0; channel < _channels; channel += 1)
            {
                mono += interleaved[baseIndex + channel];
            }

            mono /= _channels;
            PushSample(mono);
        }
    }

    /// <summary>
    /// PCM16 のインターリーブサンプルをモノラルに変換して処理します。
    /// </summary>
    private void ProcessInterleaved(ReadOnlySpan<short> interleaved)
    {
        var frames = interleaved.Length / _channels;
        for (var frameIndex = 0; frameIndex < frames; frameIndex += 1)
        {
            float mono = 0;
            var baseIndex = frameIndex * _channels;
            for (var channel = 0; channel < _channels; channel += 1)
            {
                mono += interleaved[baseIndex + channel] / 32768f;
            }

            mono /= _channels;
            PushSample(mono);
        }
    }

    /// <summary>
    /// サンプルをバッファに追加し、必要ならフレームを生成します。
    /// </summary>
    private void PushSample(float sample)
    {
        _samples[_writeIndex++] = sample;
        if (_writeIndex < _fftSize) return;

        _writeIndex = 0;
        PublishFrame();
    }

    /// <summary>
    /// FFT とスペクトル解析を行い最新フレームを更新します。
    /// </summary>
    private void PublishFrame()
    {
        for (var i = 0; i < _fftSize; i += 1)
        {
            _fftBuffer[i].X = _samples[i] * _window[i];
            _fftBuffer[i].Y = 0;
        }

        FastFourierTransform.FFT(forward: true, m: _fftM, data: _fftBuffer);

        var spectrum = BuildSpectrumBands(_fftBuffer, _sampleRate, _fftSize, _spectrumBands);
        var (low, mid, high) = ComputeLowMidHigh(spectrum, _sampleRate);

        _latest = new AudioFrame(
            Low: low,
            Mid: mid,
            High: high,
            Spectrum: spectrum,
            CapturedAtUnixMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            SampleRate: _sampleRate
        );
    }

    /// <summary>
    /// FFT 結果から対数分割のスペクトルバンドを生成します。
    /// </summary>
    private static float[] BuildSpectrumBands(Complex[] fft, int sampleRate, int fftSize, int bandCount)
    {
        var nyquist = sampleRate / 2f;
        var minHz = 20f;
        var maxHz = MathF.Min(16000f, nyquist);
        if (maxHz <= minHz) maxHz = nyquist;

        var magnitudes = new float[fftSize / 2];
        for (var i = 0; i < magnitudes.Length; i += 1)
        {
            var x = fft[i].X;
            var y = fft[i].Y;
            magnitudes[i] = MathF.Sqrt(x * x + y * y);
        }

        var bands = new float[bandCount];
        var logMin = MathF.Log(minHz);
        var logMax = MathF.Log(maxHz);

        for (var band = 0; band < bandCount; band += 1)
        {
            var t0 = band / (float)bandCount;
            var t1 = (band + 1) / (float)bandCount;
            var f0 = MathF.Exp(logMin + (logMax - logMin) * t0);
            var f1 = MathF.Exp(logMin + (logMax - logMin) * t1);

            var bin0 = (int)MathF.Floor(f0 / nyquist * magnitudes.Length);
            var bin1 = (int)MathF.Ceiling(f1 / nyquist * magnitudes.Length);
            bin0 = Math.Clamp(bin0, 0, magnitudes.Length - 1);
            bin1 = Math.Clamp(bin1, bin0 + 1, magnitudes.Length);

            float sum = 0;
            for (var bin = bin0; bin < bin1; bin += 1)
            {
                sum += magnitudes[bin];
            }

            var avg = sum / Math.Max(1, bin1 - bin0);
            var db = 20f * MathF.Log10(avg + 1e-9f); // [-inf, ...]
            // Map roughly [-80dB, 0dB] -> [0, 1]
            var normalized = Math.Clamp((db + 80f) / 80f, 0f, 1f);
            bands[band] = normalized;
        }

        return bands;
    }

    /// <summary>
    /// スペクトルを低域・中域・高域に分割して平均値を算出します。
    /// </summary>
    private static (float low, float mid, float high) ComputeLowMidHigh(float[] spectrum, int sampleRate)
    {
        // The spectrum is log-spaced between ~20Hz and min(16kHz, Nyquist).
        // Approximate low/mid/high by splitting into 10/30/40% buckets (to match the web UI defaults).
        var lowEnd = Math.Max(1, (int)MathF.Floor(spectrum.Length * 0.10f));
        var midEnd = Math.Max(lowEnd + 1, (int)MathF.Floor(spectrum.Length * 0.40f));
        var highEnd = Math.Max(midEnd + 1, (int)MathF.Floor(spectrum.Length * 0.80f));
        highEnd = Math.Min(highEnd, spectrum.Length);

        static float Avg(float[] values, int start, int end)
        {
            float total = 0;
            for (var i = start; i < end; i += 1) total += values[i];
            return total / Math.Max(1, end - start);
        }

        var low = Avg(spectrum, 0, lowEnd);
        var mid = Avg(spectrum, lowEnd, midEnd);
        var high = Avg(spectrum, midEnd, highEnd);
        return (low, mid, high);
    }

    /// <summary>
    /// Hann windowを生成します。
    /// </summary>
    private static float[] BuildHannWindow(int size)
    {
        var window = new float[size];
        for (var i = 0; i < size; i += 1)
        {
            window[i] = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / (size - 1)));
        }

        return window;
    }

    /// <summary>
    /// 収録停止時の例外を処理します。
    /// </summary>
    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null) return;
        _latest = new AudioFrame(0, 0, 0, new float[_spectrumBands], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), _sampleRate);
    }

    /// <summary>
    /// 収録と関連リソースを解放します。
    /// </summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_capture is null) return;
            _capture.DataAvailable -= OnDataAvailable;
            _capture.RecordingStopped -= OnRecordingStopped;
            _capture.StopRecording();
            _capture.Dispose();
            _capture = null;
        }
    }
}

/// <summary>
/// オーディオフレーム
/// </summary>
/// <param name="Low"></param>
/// <param name="Mid"></param>
/// <param name="High"></param>
/// <param name="Spectrum"></param>
/// <param name="CapturedAtUnixMs"></param>
/// <param name="SampleRate"></param>
internal sealed record AudioFrame(
    float Low,
    float Mid,
    float High,
    float[] Spectrum,
    long CapturedAtUnixMs,
    int SampleRate
);
