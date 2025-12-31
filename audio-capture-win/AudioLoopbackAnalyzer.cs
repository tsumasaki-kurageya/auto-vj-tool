using System.Runtime.InteropServices;
using NAudio.Dsp;
using NAudio.Wave;

namespace AudioCaptureWs;

/// <summary>
/// デスクトップ上のオーディオループバックを解析します。
/// </summary>
internal sealed class AudioLoopbackAnalyzer : IDisposable
{
    private const float ShortTermDynamicRangeSeconds = 1.0f;
    private const float SpectralRolloffThreshold = 0.85f;
    private const float NoiseFloorWindowSeconds = 2.0f;
    private const float EnergyEnvelopeWindowSeconds = 8.0f;
    private const int MultiBandEnergyCount = 6;
    private const float TempoWindowSeconds = 10.0f;
    private const float TempoUpdateIntervalSeconds = 1.0f;
    private const float BpmMin = 60.0f;
    private const float BpmMax = 200.0f;
    private const float BeatSnapFloor = 0.05f;
    private const float BeatSnapMultiplier = 2.5f;
    private const float TempoSmoothing = 0.15f;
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
    private float[] _rmsHistory = Array.Empty<float>();
    private int _rmsHistoryIndex;
    private int _rmsHistoryCount;
    private volatile bool _spectralFlatnessEnabled;
    private volatile bool _spectralFluxEnabled;
    private volatile bool _transientEnabled;
    private volatile bool _zeroCrossingRateEnabled;
    private volatile bool _noiseFloorEnabled;
    private volatile bool _energyEnvelopeEnabled;
    private volatile bool _beatTrackingEnabled;
    private float[] _previousMagnitudes = Array.Empty<float>();
    private bool _hasPreviousMagnitudes;
    private float[] _onsetHistory = Array.Empty<float>();
    private float[] _onsetScratch = Array.Empty<float>();
    private int _onsetIndex;
    private int _onsetCount;
    private int _tempoUpdateCounter;
    private int _tempoUpdateIntervalFrames;
    private float _framesPerSecond;
    private float _currentBpm;
    private float _beatPhase;
    private float _framesPerBeat;
    private float _onsetAverage;
    private float[] _noiseFloorHistory = Array.Empty<float>();
    private int _noiseFloorIndex;
    private int _noiseFloorCount;
    private float[] _energyEnvelopeHistory = Array.Empty<float>();
    private int _energyEnvelopeIndex;
    private int _energyEnvelopeCount;
    private float _energyEnvelopeSum;
    private static readonly float[] EmptyMultiBandEnergies = new float[MultiBandEnergyCount];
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
            var dynamicRangeWindowFrames = ComputeDynamicRangeWindowFrames(_sampleRate, _fftSize);
            _rmsHistory = new float[dynamicRangeWindowFrames];
            _rmsHistoryIndex = 0;
            _rmsHistoryCount = 0;
            _previousMagnitudes = new float[_fftSize / 2];
            _hasPreviousMagnitudes = false;
            _framesPerSecond = _sampleRate / (float)_fftSize;
            var tempoWindowFrames = Math.Max(1, (int)MathF.Round(_framesPerSecond * TempoWindowSeconds));
            _onsetHistory = new float[tempoWindowFrames];
            _onsetScratch = new float[tempoWindowFrames];
            _onsetIndex = 0;
            _onsetCount = 0;
            _tempoUpdateIntervalFrames = Math.Max(1, (int)MathF.Round(_framesPerSecond * TempoUpdateIntervalSeconds));
            _tempoUpdateCounter = 0;
            _currentBpm = 0f;
            _beatPhase = 0f;
            _framesPerBeat = 0f;
            _onsetAverage = 0f;
            var noiseFloorFrames = Math.Max(1, (int)MathF.Round(_framesPerSecond * NoiseFloorWindowSeconds));
            _noiseFloorHistory = new float[noiseFloorFrames];
            _noiseFloorIndex = 0;
            _noiseFloorCount = 0;
            var energyEnvelopeFrames = Math.Max(1, (int)MathF.Round(_framesPerSecond * EnergyEnvelopeWindowSeconds));
            _energyEnvelopeHistory = new float[energyEnvelopeFrames];
            _energyEnvelopeIndex = 0;
            _energyEnvelopeCount = 0;
            _energyEnvelopeSum = 0f;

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
        _rmsHistoryIndex = 0;
        _rmsHistoryCount = 0;
        _hasPreviousMagnitudes = false;
        _onsetIndex = 0;
        _onsetCount = 0;
        _tempoUpdateCounter = 0;
        _currentBpm = 0f;
        _beatPhase = 0f;
        _framesPerBeat = 0f;
        _onsetAverage = 0f;
        _noiseFloorIndex = 0;
        _noiseFloorCount = 0;
        _energyEnvelopeIndex = 0;
        _energyEnvelopeCount = 0;
        _energyEnvelopeSum = 0f;
    }

    /// <summary>
    /// スペクトルフラットネス解析の有効/無効を設定します。
    /// </summary>
    public void SetSpectralFlatnessEnabled(bool enabled)
    {
        _spectralFlatnessEnabled = enabled;
    }

    /// <summary>
    /// スペクトルフラックス解析の有効/無効を設定します。
    /// </summary>
    public void SetSpectralFluxEnabled(bool enabled)
    {
        if (enabled != _spectralFluxEnabled)
        {
            _hasPreviousMagnitudes = false;
        }

        _spectralFluxEnabled = enabled;
    }

    /// <summary>
    /// オンセット/トランジェント解析の有効/無効を設定します。
    /// </summary>
    public void SetTransientEnabled(bool enabled)
    {
        if (enabled != _transientEnabled)
        {
            _hasPreviousMagnitudes = false;
        }

        _transientEnabled = enabled;
    }

    /// <summary>
    /// ゼロ交差率解析の有効/無効を設定します。
    /// </summary>
    public void SetZeroCrossingRateEnabled(bool enabled)
    {
        _zeroCrossingRateEnabled = enabled;
    }

    /// <summary>
    /// ノイズフロア解析の有効/無効を設定します。
    /// </summary>
    public void SetNoiseFloorEnabled(bool enabled)
    {
        if (enabled != _noiseFloorEnabled)
        {
            _noiseFloorIndex = 0;
            _noiseFloorCount = 0;
        }

        _noiseFloorEnabled = enabled;
    }

    /// <summary>
    /// 累積エネルギー/エンベロープ解析の有効/無効を設定します。
    /// </summary>
    public void SetEnergyEnvelopeEnabled(bool enabled)
    {
        if (enabled != _energyEnvelopeEnabled)
        {
            _energyEnvelopeIndex = 0;
            _energyEnvelopeCount = 0;
            _energyEnvelopeSum = 0f;
        }

        _energyEnvelopeEnabled = enabled;
    }

    /// <summary>
    /// BPM/拍位置解析の有効/無効を設定します。
    /// </summary>
    public void SetBeatTrackingEnabled(bool enabled)
    {
        if (enabled != _beatTrackingEnabled)
        {
            _hasPreviousMagnitudes = false;
            _onsetIndex = 0;
            _onsetCount = 0;
            _tempoUpdateCounter = 0;
            _currentBpm = 0f;
            _beatPhase = 0f;
            _framesPerBeat = 0f;
            _onsetAverage = 0f;
        }

        _beatTrackingEnabled = enabled;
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

        var (rms, peak) = ComputeRmsAndPeak(_samples);
        var zeroCrossingRate = _zeroCrossingRateEnabled ? ComputeZeroCrossingRate(_samples) : 0f;
        var noiseFloor = _noiseFloorEnabled ? UpdateNoiseFloor(rms) : 0f;
        var energyEnvelope = _energyEnvelopeEnabled ? UpdateEnergyEnvelope(rms) : 0f;
        var peakRmsDiff = MathF.Max(0f, peak - rms);
        var crestFactor = rms > 1e-6f ? peak / rms : 0f;
        var shortTermDynamicRange = UpdateShortTermDynamicRange(rms);
        var computeDiffMetrics = (_spectralFluxEnabled || _transientEnabled || _beatTrackingEnabled) &&
                                 _previousMagnitudes.Length == _fftSize / 2;
        var (spectrum, spectralCentroid, spectralBandwidth, spectralRolloff, spectralFlatness, spectralFlux, transientStrength, onsetStrength) =
            BuildSpectrumBandsAndMetrics(
                _fftBuffer,
                _sampleRate,
                _fftSize,
                _spectrumBands,
                _spectralFlatnessEnabled,
                _spectralFluxEnabled,
                _transientEnabled,
                computeDiffMetrics,
                _previousMagnitudes,
                _hasPreviousMagnitudes
            );
        _hasPreviousMagnitudes = computeDiffMetrics;
        var (low, mid, high) = ComputeLowMidHigh(spectrum, _sampleRate);
        var (lowRatio, midRatio, highRatio) = ComputeBandRatios(low, mid, high);
        var multiBandEnergies = ComputeMultiBandEnergies(spectrum);
        if (_beatTrackingEnabled)
        {
            UpdateBeatTracking(onsetStrength);
        }

        _latest = new AudioFrame(
            Low: low,
            Mid: mid,
            High: high,
            Volume: rms,
            PeakRmsDiff: peakRmsDiff,
            CrestFactor: crestFactor,
            ShortTermDynamicRange: shortTermDynamicRange,
            SpectralCentroid: spectralCentroid,
            SpectralBandwidth: spectralBandwidth,
            SpectralRolloff: spectralRolloff,
            SpectralFlatness: spectralFlatness,
            SpectralFlux: spectralFlux,
            TransientStrength: transientStrength,
            ZeroCrossingRate: zeroCrossingRate,
            NoiseFloor: noiseFloor,
            EnergyEnvelope: energyEnvelope,
            LowRatio: lowRatio,
            MidRatio: midRatio,
            HighRatio: highRatio,
            MultiBandEnergies: multiBandEnergies,
            Bpm: _currentBpm,
            BeatPhase: _beatPhase,
            Spectrum: spectrum,
            CapturedAtUnixMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            SampleRate: _sampleRate
        );
    }

    /// <summary>
    /// FFT 結果から対数分割のスペクトルバンドと指標を生成します。
    /// </summary>
    private static (float[] bands, float spectralCentroid, float spectralBandwidth, float spectralRolloff, float spectralFlatness, float spectralFlux, float transientStrength, float onsetStrength)
        BuildSpectrumBandsAndMetrics(
            Complex[] fft,
            int sampleRate,
            int fftSize,
            int bandCount,
            bool computeSpectralFlatness,
            bool computeSpectralFlux,
            bool computeTransient,
            bool computeDiffMetrics,
            float[] previousMagnitudes,
            bool hasPreviousMagnitudes)
    {
        var nyquist = sampleRate / 2f;
        var minHz = 20f;
        var maxHz = MathF.Min(16000f, nyquist);
        if (maxHz <= minHz) maxHz = nyquist;

        var magnitudes = new float[fftSize / 2];
        double weightedSum = 0;
        double magnitudeSum = 0;
        double logSum = 0;
        var flatnessCount = 0;
        double fluxSum = 0;
        double transientSum = 0;
        if (computeDiffMetrics && previousMagnitudes.Length != magnitudes.Length)
        {
            computeDiffMetrics = false;
            computeSpectralFlux = false;
            computeTransient = false;
        }
        for (var i = 0; i < magnitudes.Length; i += 1)
        {
            var x = fft[i].X;
            var y = fft[i].Y;
            var magnitude = MathF.Sqrt(x * x + y * y);
            magnitudes[i] = magnitude;

            var previousMagnitude = 0f;
            if (computeDiffMetrics && hasPreviousMagnitudes)
            {
                previousMagnitude = previousMagnitudes[i];
            }
            if (computeDiffMetrics)
            {
                previousMagnitudes[i] = magnitude;
            }

            var freq = i * sampleRate / (float)fftSize;
            if (freq < minHz || freq > maxHz) continue;
            weightedSum += magnitude * freq;
            magnitudeSum += magnitude;
            if (computeSpectralFlatness)
            {
                logSum += Math.Log(magnitude + 1e-12f);
                flatnessCount++;
            }
            if (computeDiffMetrics && hasPreviousMagnitudes)
            {
                var diff = magnitude - previousMagnitude;
                if (diff > 0)
                {
                    fluxSum += diff;
                    if (computeTransient)
                    {
                        var freqWeight = (freq - minHz) / MathF.Max(1f, maxHz - minHz);
                        transientSum += diff * freqWeight;
                    }
                }
            }
        }

        float spectralCentroid = 0f;
        float spectralBandwidth = 0f;
        float spectralRolloff = 0f;
        float spectralFlatness = 0f;
        float spectralFlux = 0f;
        float transientStrength = 0f;
        float onsetStrength = 0f;
        float centroidHz = 0f;
        if (magnitudeSum > 1e-9)
        {
            centroidHz = (float)(weightedSum / magnitudeSum);
            spectralCentroid = Math.Clamp((centroidHz - minHz) / MathF.Max(1f, maxHz - minHz), 0f, 1f);

            double varianceSum = 0;
            for (var i = 0; i < magnitudes.Length; i += 1)
            {
                var freq = i * sampleRate / (float)fftSize;
                if (freq < minHz || freq > maxHz) continue;
                var diff = freq - centroidHz;
                varianceSum += magnitudes[i] * diff * diff;
            }

            var variance = varianceSum / magnitudeSum;
            var bandwidthHz = MathF.Sqrt((float)variance);
            spectralBandwidth = Math.Clamp(bandwidthHz / MathF.Max(1f, maxHz - minHz), 0f, 1f);

            var target = magnitudeSum * SpectralRolloffThreshold;
            double cumulative = 0;
            var rolloffHz = maxHz;
            for (var i = 0; i < magnitudes.Length; i += 1)
            {
                var freq = i * sampleRate / (float)fftSize;
                if (freq < minHz) continue;
                if (freq > maxHz) break;

                cumulative += magnitudes[i];
                if (cumulative >= target)
                {
                    rolloffHz = freq;
                    break;
                }
            }

            spectralRolloff = Math.Clamp((rolloffHz - minHz) / MathF.Max(1f, maxHz - minHz), 0f, 1f);

            if (computeSpectralFlatness && flatnessCount > 0)
            {
                var arithmeticMean = magnitudeSum / flatnessCount;
                var geometricMean = Math.Exp(logSum / flatnessCount);
                if (arithmeticMean > 1e-12)
                {
                    spectralFlatness = (float)(geometricMean / arithmeticMean);
                    spectralFlatness = Math.Clamp(spectralFlatness, 0f, 1f);
                }
            }
        }

        if (computeDiffMetrics && hasPreviousMagnitudes && magnitudeSum > 1e-9)
        {
            onsetStrength = (float)(fluxSum / magnitudeSum);
            onsetStrength = Math.Clamp(onsetStrength, 0f, 1f);
            if (computeSpectralFlux)
            {
                spectralFlux = onsetStrength;
            }
        }

        if (computeTransient && hasPreviousMagnitudes && magnitudeSum > 1e-9)
        {
            transientStrength = (float)(transientSum / magnitudeSum);
            transientStrength = Math.Clamp(transientStrength, 0f, 1f);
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

        return (bands, spectralCentroid, spectralBandwidth, spectralRolloff, spectralFlatness, spectralFlux, transientStrength, onsetStrength);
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
    /// 低域・中域・高域の比率を算出します。
    /// </summary>
    private static (float lowRatio, float midRatio, float highRatio) ComputeBandRatios(float low, float mid, float high)
    {
        var total = low + mid + high;
        if (total <= 1e-6f) return (0f, 0f, 0f);
        return (low / total, mid / total, high / total);
    }

    /// <summary>
    /// スペクトルを複数バンドに分割して平均値を算出します。
    /// </summary>
    private static float[] ComputeMultiBandEnergies(float[] spectrum)
    {
        var bands = new float[MultiBandEnergyCount];
        if (spectrum.Length == 0) return bands;

        for (var band = 0; band < bands.Length; band += 1)
        {
            var start = band * spectrum.Length / bands.Length;
            var end = (band + 1) * spectrum.Length / bands.Length;
            if (end <= start)
            {
                end = Math.Min(spectrum.Length, start + 1);
            }

            float sum = 0;
            for (var i = start; i < end; i += 1)
            {
                sum += spectrum[i];
            }

            bands[band] = sum / Math.Max(1, end - start);
        }

        return bands;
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
    /// RMS とピーク値を算出します。
    /// </summary>
    private static (float rms, float peak) ComputeRmsAndPeak(float[] samples)
    {
        if (samples.Length == 0) return (0f, 0f);

        double sumSquares = 0;
        float peak = 0f;
        for (var i = 0; i < samples.Length; i += 1)
        {
            var sample = samples[i];
            sumSquares += sample * sample;
            var abs = MathF.Abs(sample);
            if (abs > peak)
            {
                peak = abs;
            }
        }

        var rms = MathF.Sqrt((float)(sumSquares / samples.Length));
        return (Math.Clamp(rms, 0f, 1f), Math.Clamp(peak, 0f, 1f));
    }

    /// <summary>
    /// ゼロ交差率を算出します。
    /// </summary>
    private static float ComputeZeroCrossingRate(float[] samples)
    {
        if (samples.Length < 2) return 0f;

        var crossings = 0;
        var prevPositive = samples[0] >= 0f;
        for (var i = 1; i < samples.Length; i += 1)
        {
            var currentPositive = samples[i] >= 0f;
            if (currentPositive != prevPositive)
            {
                crossings++;
                prevPositive = currentPositive;
            }
        }

        var rate = crossings / (float)(samples.Length - 1);
        return Math.Clamp(rate, 0f, 1f);
    }

    /// <summary>
    /// ノイズフロアを更新します。
    /// </summary>
    private float UpdateNoiseFloor(float rms)
    {
        if (_noiseFloorHistory.Length == 0) return 0f;

        _noiseFloorHistory[_noiseFloorIndex] = rms;
        _noiseFloorIndex = (_noiseFloorIndex + 1) % _noiseFloorHistory.Length;
        if (_noiseFloorCount < _noiseFloorHistory.Length)
        {
            _noiseFloorCount++;
        }

        float min = float.MaxValue;
        for (var i = 0; i < _noiseFloorCount; i += 1)
        {
            var value = _noiseFloorHistory[i];
            if (value < min) min = value;
        }

        if (min == float.MaxValue) return 0f;
        return Math.Clamp(min, 0f, 1f);
    }

    /// <summary>
    /// 累積エネルギー/エンベロープを更新します。
    /// </summary>
    private float UpdateEnergyEnvelope(float rms)
    {
        if (_energyEnvelopeHistory.Length == 0) return 0f;

        if (_energyEnvelopeCount == _energyEnvelopeHistory.Length)
        {
            _energyEnvelopeSum -= _energyEnvelopeHistory[_energyEnvelopeIndex];
        }
        else
        {
            _energyEnvelopeCount++;
        }

        _energyEnvelopeHistory[_energyEnvelopeIndex] = rms;
        _energyEnvelopeSum += rms;
        _energyEnvelopeIndex = (_energyEnvelopeIndex + 1) % _energyEnvelopeHistory.Length;

        var average = _energyEnvelopeSum / Math.Max(1, _energyEnvelopeCount);
        return Math.Clamp(average, 0f, 1f);
    }

    /// <summary>
    /// 短期ダイナミックレンジを更新します。
    /// </summary>
    private float UpdateShortTermDynamicRange(float rms)
    {
        if (_rmsHistory.Length == 0) return 0f;

        _rmsHistory[_rmsHistoryIndex] = rms;
        _rmsHistoryIndex = (_rmsHistoryIndex + 1) % _rmsHistory.Length;
        if (_rmsHistoryCount < _rmsHistory.Length)
        {
            _rmsHistoryCount++;
        }

        float min = float.MaxValue;
        float max = float.MinValue;
        for (var i = 0; i < _rmsHistoryCount; i += 1)
        {
            var value = _rmsHistory[i];
            if (value < min) min = value;
            if (value > max) max = value;
        }

        if (_rmsHistoryCount == 0) return 0f;
        var range = MathF.Max(0f, max - min);
        return Math.Clamp(range, 0f, 1f);
    }

    /// <summary>
    /// BPM/拍位置の推定を更新します。
    /// </summary>
    private void UpdateBeatTracking(float onsetStrength)
    {
        if (_onsetHistory.Length == 0 || _framesPerSecond <= 0f)
        {
            _currentBpm = 0f;
            _beatPhase = 0f;
            return;
        }

        _onsetHistory[_onsetIndex] = onsetStrength;
        _onsetIndex = (_onsetIndex + 1) % _onsetHistory.Length;
        if (_onsetCount < _onsetHistory.Length)
        {
            _onsetCount++;
        }

        if (_framesPerBeat > 0f)
        {
            _beatPhase += 1f / _framesPerBeat;
            if (_beatPhase >= 1f)
            {
                _beatPhase -= 1f;
            }
        }

        if (_onsetAverage <= 0f)
        {
            _onsetAverage = onsetStrength;
        }
        else
        {
            _onsetAverage = _onsetAverage * 0.9f + onsetStrength * 0.1f;
        }

        var snapThreshold = MathF.Max(BeatSnapFloor, _onsetAverage * BeatSnapMultiplier);
        if (onsetStrength >= snapThreshold)
        {
            _beatPhase = 0f;
        }

        _tempoUpdateCounter++;
        if (_tempoUpdateCounter < _tempoUpdateIntervalFrames) return;
        _tempoUpdateCounter = 0;

        var bpmEstimate = EstimateBpm();
        if (bpmEstimate <= 0f) return;

        if (_currentBpm <= 0f)
        {
            _currentBpm = bpmEstimate;
        }
        else
        {
            _currentBpm += (bpmEstimate - _currentBpm) * TempoSmoothing;
        }

        if (_currentBpm > 0f)
        {
            _framesPerBeat = _framesPerSecond * 60f / _currentBpm;
        }
    }

    private float EstimateBpm()
    {
        var count = _onsetCount;
        if (count < 2) return 0f;

        var minLag = (int)MathF.Round(_framesPerSecond * 60f / BpmMax);
        var maxLag = (int)MathF.Round(_framesPerSecond * 60f / BpmMin);
        minLag = Math.Max(1, minLag);
        maxLag = Math.Min(maxLag, count - 1);
        if (maxLag <= minLag) return 0f;

        var bufferLength = _onsetHistory.Length;
        var start = _onsetIndex - count;
        if (start < 0) start += bufferLength;
        for (var i = 0; i < count; i += 1)
        {
            var index = start + i;
            if (index >= bufferLength) index -= bufferLength;
            _onsetScratch[i] = _onsetHistory[index];
        }

        double energy = 0;
        for (var i = 0; i < count; i += 1)
        {
            energy += _onsetScratch[i];
        }
        if (energy <= 1e-3) return 0f;

        double bestScore = 0;
        var bestLag = 0;
        for (var lag = minLag; lag <= maxLag; lag += 1)
        {
            double sum = 0;
            var end = count - lag;
            for (var i = 0; i < end; i += 1)
            {
                sum += _onsetScratch[i] * _onsetScratch[i + lag];
            }

            if (sum > bestScore)
            {
                bestScore = sum;
                bestLag = lag;
            }
        }

        if (bestLag <= 0) return 0f;
        return 60f * _framesPerSecond / bestLag;
    }

    /// <summary>
    /// 短期ダイナミックレンジの窓サイズ（フレーム数）を計算します。
    /// </summary>
    private static int ComputeDynamicRangeWindowFrames(int sampleRate, int fftSize)
    {
        if (sampleRate <= 0 || fftSize <= 0) return 1;
        var framesPerSecond = sampleRate / (float)fftSize;
        return Math.Max(1, (int)MathF.Round(framesPerSecond * ShortTermDynamicRangeSeconds));
    }

    /// <summary>
    /// 収録停止時の例外を処理します。
    /// </summary>
    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null) return;
        _latest = new AudioFrame(
            Low: 0,
            Mid: 0,
            High: 0,
            Volume: 0,
            PeakRmsDiff: 0,
            CrestFactor: 0,
            ShortTermDynamicRange: 0,
            SpectralCentroid: 0,
            SpectralBandwidth: 0,
            SpectralRolloff: 0,
            SpectralFlatness: 0,
            SpectralFlux: 0,
            TransientStrength: 0,
            ZeroCrossingRate: 0,
            NoiseFloor: 0,
            EnergyEnvelope: 0,
            LowRatio: 0,
            MidRatio: 0,
            HighRatio: 0,
            MultiBandEnergies: EmptyMultiBandEnergies,
            Bpm: 0,
            BeatPhase: 0,
            Spectrum: new float[_spectrumBands],
            CapturedAtUnixMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            SampleRate: _sampleRate
        );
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
    float Volume,
    float PeakRmsDiff,
    float CrestFactor,
    float ShortTermDynamicRange,
    float SpectralCentroid,
    float SpectralBandwidth,
    float SpectralRolloff,
    float SpectralFlatness,
    float SpectralFlux,
    float TransientStrength,
    float ZeroCrossingRate,
    float NoiseFloor,
    float EnergyEnvelope,
    float LowRatio,
    float MidRatio,
    float HighRatio,
    float[] MultiBandEnergies,
    float Bpm,
    float BeatPhase,
    float[] Spectrum,
    long CapturedAtUnixMs,
    int SampleRate
);
