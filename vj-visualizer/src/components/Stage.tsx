import { useEffect, useRef, useState } from "react";
import * as THREE from "three";

const sparkCount = 520;
const starCount = 700;
const socketTimeoutMs = 250;
const defaultSocketUrl = "ws://localhost:8787";

/** 0〜1に収まるように数値をクランプする */
const clamp01 = (value: number) => Math.min(1, Math.max(0, value));

/**
 * バンド値を0〜1の範囲に正規化する（255スケールにも対応）
 */
const normalizeBandValue = (value: number) => {
  if (Number.isNaN(value)) return null;
  const normalized = value > 1 ? value / 255 : value;
  return clamp01(normalized);
};

/** 配列の指定範囲の平均値を計算する */
const averageArrayRange = (data: number[], start: number, end: number) => {
  let total = 0;
  const safeEnd = Math.min(data.length, end);
  for (let i = start; i < safeEnd; i += 1) {
    const entry = data[i];
    if (typeof entry === "number") total += entry;
  }
  return total / Math.max(1, safeEnd - start);
};

/** VJ用のThree.jsシーンを描画するメインコンポーネント */
const Stage = () => {
  const containerRef = useRef<HTMLDivElement>(null);
  const bandAveragesRef = useRef({ low: 0, mid: 0, high: 0 });
  const pulseRef = useRef(0);
  const [debugVisible, setDebugVisible] = useState(false);
  const debugVisibleRef = useRef(false);

  const debugLowRef = useRef<HTMLDivElement>(null);
  const debugMidRef = useRef<HTMLDivElement>(null);
  const debugHighRef = useRef<HTMLDivElement>(null);

  const socketRef = useRef<WebSocket | null>(null);
  const socketBandsRef = useRef<{
    low: number;
    mid: number;
    high: number;
  } | null>(null);
  const socketUpdatedAtRef = useRef(0);

  /** WebSocketペイロードをlow/mid/highに正規化して取り出す */
  const parseSocketPayload = (payload: unknown) => {
    if (!payload || typeof payload !== "object") return null;
    const data = payload as Record<string, unknown>;
    let low: number | null = null;
    let mid: number | null = null;
    let high: number | null = null;

    if (Array.isArray(data.bands) && data.bands.length >= 3) {
      [low, mid, high] = data.bands as number[];
    } else if (
      typeof data.low === "number" &&
      typeof data.mid === "number" &&
      typeof data.high === "number"
    ) {
      low = data.low;
      mid = data.mid;
      high = data.high;
    } else if (Array.isArray(data.spectrum) && data.spectrum.length > 0) {
      const spectrum = data.spectrum as number[];
      const lowEnd = Math.floor(spectrum.length * 0.1);
      const midEnd = Math.floor(spectrum.length * 0.4);
      const highEnd = Math.floor(spectrum.length * 0.8);
      low = averageArrayRange(spectrum, 0, lowEnd);
      mid = averageArrayRange(spectrum, lowEnd, midEnd);
      high = averageArrayRange(spectrum, midEnd, highEnd);
    }

    if (low === null || mid === null || high === null) return null;

    const normalized = {
      low: normalizeBandValue(low),
      mid: normalizeBandValue(mid),
      high: normalizeBandValue(high),
    };

    if (
      normalized.low === null ||
      normalized.mid === null ||
      normalized.high === null
    ) {
      return null;
    }

    return normalized as { low: number; mid: number; high: number };
  };

  /** WebSocket接続を確立し、受信データをバンド値として保存する */
  const connectSocket = (url: string) => {
    if (!url) return;
    if (socketRef.current && socketRef.current.readyState !== WebSocket.CLOSED)
      return;

    try {
      socketRef.current = new WebSocket(url);
    } catch (error) {
      socketRef.current = null;
      return;
    }

    const activeSocket = socketRef.current;
    if (!activeSocket) return;

    /** close時は参照をクリアする */
    activeSocket.addEventListener("close", () => {
      if (socketRef.current !== activeSocket) return;
      socketRef.current = null;
      socketBandsRef.current = null;
    });

    /** error時は必要に応じて参照を確認するだけに留める */
    activeSocket.addEventListener("error", () => {
      if (socketRef.current !== activeSocket) return;
    });

    /** message時にJSONをパースしてバンド値を更新する */
    activeSocket.addEventListener("message", (event) => {
      if (socketRef.current !== activeSocket) return;
      if (typeof event.data !== "string") return;
      let payload: unknown = null;
      try {
        payload = JSON.parse(event.data);
      } catch (error) {
        return;
      }

      const bands = parseSocketPayload(payload);
      if (bands) {
        socketBandsRef.current = bands;
        socketUpdatedAtRef.current = performance.now();
      }
    });
  };

  /** WebSocket接続を安全に切断する */
  const disconnectSocket = () => {
    const activeSocket = socketRef.current;
    if (!activeSocket) return;
    socketRef.current = null;
    socketBandsRef.current = null;
    try {
      activeSocket.close();
    } catch (error) {
      // ignore
    }
  };

  // デバッグ表示の状態をrefへ同期する
  useEffect(() => {
    debugVisibleRef.current = debugVisible;
  }, [debugVisible]);

  // Gキーでデバッグ表示を切り替える
  useEffect(() => {
    /** キー入力でデバッグ表示をトグルする */
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key.toLowerCase() !== "g") return;
      setDebugVisible((prev) => !prev);
    };

    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, []);

  // Three.jsのシーンとアニメーションループを初期化する
  useEffect(() => {
    const container = containerRef.current;
    if (!container) return;

    const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
    renderer.setSize(window.innerWidth, window.innerHeight);
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    container.appendChild(renderer.domElement);

    const scene = new THREE.Scene();

    const camera = new THREE.PerspectiveCamera(
      55,
      window.innerWidth / window.innerHeight,
      0.1,
      100
    );
    camera.position.set(0, 0, 6);
    const cameraBase = camera.position.clone();

    const ambient = new THREE.AmbientLight(0xffffff, 0.5);
    const keyLight = new THREE.PointLight(0x88ccff, 1.4, 20);
    keyLight.position.set(3, 2, 6);
    const fillLight = new THREE.PointLight(0xff6699, 0.8, 18);
    fillLight.position.set(-3, -2, 4);
    scene.add(ambient, keyLight, fillLight);

    const coreGeometry = new THREE.IcosahedronGeometry(1.35, 3);
    const coreMaterial = new THREE.MeshStandardMaterial({
      color: new THREE.Color("#5df0ff"),
      emissive: new THREE.Color("#2b2f55"),
      roughness: 0.22,
      metalness: 0.6,
    });
    const core = new THREE.Mesh(coreGeometry, coreMaterial);
    scene.add(core);
    const coreBasePositions = new Float32Array(
      coreGeometry.attributes.position.array
    );

    const starGeometry = new THREE.BufferGeometry();
    const starPositions = new Float32Array(starCount * 3);
    for (let i = 0; i < starCount; i += 1) {
      const radius = 8 + Math.random() * 10;
      const theta = Math.random() * Math.PI * 2;
      const phi = Math.acos(2 * Math.random() - 1);
      starPositions[i * 3] = radius * Math.sin(phi) * Math.cos(theta);
      starPositions[i * 3 + 1] = radius * Math.sin(phi) * Math.sin(theta);
      starPositions[i * 3 + 2] = radius * Math.cos(phi);
    }
    starGeometry.setAttribute(
      "position",
      new THREE.BufferAttribute(starPositions, 3)
    );
    const starMaterial = new THREE.PointsMaterial({
      color: new THREE.Color("#f04d7a"),
      size: 0.065,
      transparent: true,
      opacity: 0.75,
      blending: THREE.AdditiveBlending,
    });
    const stars = new THREE.Points(starGeometry, starMaterial);
    scene.add(stars);

    const sparkGeometry = new THREE.BufferGeometry();
    const sparkPositions = new Float32Array(sparkCount * 3);
    const sparkVelocities = new Float32Array(sparkCount * 3);
    const sparkLives = new Float32Array(sparkCount);
    sparkGeometry.setAttribute(
      "position",
      new THREE.BufferAttribute(sparkPositions, 3)
    );
    const sparkMaterial = new THREE.PointsMaterial({
      color: new THREE.Color("#7cfffb"),
      size: 0.13,
      transparent: true,
      opacity: 0.85,
      blending: THREE.AdditiveBlending,
      depthWrite: false,
    });
    const sparks = new THREE.Points(sparkGeometry, sparkMaterial);
    scene.add(sparks);

    const sparkActiveCount = Math.floor(sparkCount * 0.7);

    // スパークの初期位置・速度・寿命をリセットする
    const resetSpark = (index: number, intensity: number) => {
      if (index >= sparkActiveCount) {
        const stride = index * 3;
        sparkPositions[stride] = 9999;
        sparkPositions[stride + 1] = 9999;
        sparkPositions[stride + 2] = 9999;
        sparkLives[index] = 0;
        return;
      }

      const stride = index * 3;
      const theta = Math.random() * Math.PI * 2;
      const phi = Math.acos(2 * Math.random() - 1);
      const radius = 1.6 + Math.random() * 0.8;
      const dirX = Math.sin(phi) * Math.cos(theta);
      const dirY = Math.sin(phi) * Math.sin(theta);
      const dirZ = Math.cos(phi);

      sparkPositions[stride] = dirX * radius;
      sparkPositions[stride + 1] = dirY * radius;
      sparkPositions[stride + 2] = dirZ * radius;

      const speed = 0.7 + intensity * 2.6 + Math.random() * 1.1;
      sparkVelocities[stride] = dirX * speed;
      sparkVelocities[stride + 1] = dirY * speed;
      sparkVelocities[stride + 2] = dirZ * speed;
      sparkLives[index] = 0.35 + Math.random() * 0.9;
    };

    const clock = new THREE.Clock();

    /** フレームごとの更新と描画を行うループ */
    const animate = () => {
      const delta = clock.getDelta();
      const elapsed = clock.elapsedTime;
      const now = performance.now();
      let hasBands = false;

      const socketBands = socketBandsRef.current;
      if (socketBands && now - socketUpdatedAtRef.current < socketTimeoutMs) {
        const normalized = {
          low: clamp01(socketBands.low),
          mid: clamp01(socketBands.mid),
          high: clamp01(socketBands.high),
        };
        bandAveragesRef.current = normalized;
        hasBands = true;
      }

      const bandAverages = bandAveragesRef.current;

      if (hasBands) {
        const energy =
          (bandAverages.low + bandAverages.mid + bandAverages.high) / 3;
        pulseRef.current += (energy - pulseRef.current) * 0.08;

        const baseHue = (0.55 + bandAverages.high * 0.25 + elapsed * 0.02) % 1;
        const hue = (baseHue + 1) % 1;
        coreMaterial.color.setHSL((hue + 0.08) % 1, 0.7, 0.6);
        coreMaterial.emissive.setHSL(hue, 0.8, 0.35 + pulseRef.current * 0.2);
        starMaterial.color.setHSL((hue + 0.6) % 1, 0.75, 0.6);
        sparkMaterial.color.setHSL((hue + 0.7) % 1, 0.95, 0.7);

        const scale = 1 + pulseRef.current * 0.9 + bandAverages.low * 0.4;
        core.scale.set(scale, scale, scale);

        core.rotation.x += 0.004 + bandAverages.mid * 0.02;
        core.rotation.y += 0.003 + bandAverages.high * 0.03;

        stars.rotation.y += 0.001 + bandAverages.high * 0.01;
        stars.rotation.x -= 0.0006 + bandAverages.low * 0.004;
      } else {
        core.rotation.x += 0.003;
        core.rotation.y += 0.0025;
        stars.rotation.y += 0.0007;
      }

      if (debugVisibleRef.current) {
        const lowBar = debugLowRef.current;
        const midBar = debugMidRef.current;
        const highBar = debugHighRef.current;
        if (lowBar)
          lowBar.style.width = `${Math.min(100, bandAverages.low * 100)}%`;
        if (midBar)
          midBar.style.width = `${Math.min(100, bandAverages.mid * 100)}%`;
        if (highBar)
          highBar.style.width = `${Math.min(100, bandAverages.high * 100)}%`;
      }

      const lowDrive = hasBands ? bandAverages.low : 0.08;
      const highDrive = hasBands ? bandAverages.high : 0.1;
      const corePositions = coreGeometry.attributes.position
        .array as Float32Array;

      for (let i = 0; i < corePositions.length; i += 3) {
        const baseX = coreBasePositions[i];
        const baseY = coreBasePositions[i + 1];
        const baseZ = coreBasePositions[i + 2];
        const wave =
          Math.sin(elapsed * 2.1 + i * 0.15) * 0.08 +
          Math.sin(elapsed * 3.3 + i * 0.1) * 0.05;
        const scale = 1 + lowDrive * (0.35 + wave);
        corePositions[i] = baseX * scale;
        corePositions[i + 1] = baseY * scale;
        corePositions[i + 2] = baseZ * scale;
      }
      coreGeometry.attributes.position.needsUpdate = true;
      coreGeometry.computeVertexNormals();

      const sparkIntensity = highDrive + 0.2;
      for (let i = 0; i < sparkCount; i += 1) {
        const life = (sparkLives[i] -= delta);
        if (life <= 0) {
          resetSpark(i, sparkIntensity);
          continue;
        }
        if (i >= sparkActiveCount) continue;
        const stride = i * 3;
        sparkPositions[stride] += sparkVelocities[stride] * delta;
        sparkPositions[stride + 1] += sparkVelocities[stride + 1] * delta;
        sparkPositions[stride + 2] += sparkVelocities[stride + 2] * delta;
        sparkVelocities[stride] *= 0.985;
        sparkVelocities[stride + 1] *= 0.985;
        sparkVelocities[stride + 2] *= 0.985;
      }
      sparkGeometry.attributes.position.needsUpdate = true;

      camera.position.copy(cameraBase);
      core.position.z = Math.sin(elapsed * 0.8) * 0.15;
      renderer.render(scene, camera);
      requestAnimationFrame(animate);
    };

    /** リサイズ時にカメラとレンダラを更新する */
    const handleResize = () => {
      renderer.setSize(window.innerWidth, window.innerHeight);
      camera.aspect = window.innerWidth / window.innerHeight;
      camera.updateProjectionMatrix();
    };

    window.addEventListener("resize", handleResize);
    animate();

    return () => {
      window.removeEventListener("resize", handleResize);
      renderer.dispose();
      starGeometry.dispose();
      sparkGeometry.dispose();
      coreGeometry.dispose();
      coreMaterial.dispose();
      starMaterial.dispose();
      sparkMaterial.dispose();
      container.removeChild(renderer.domElement);
    };
  }, []);

  // 既定のWebSocketに接続し、アンマウント時に切断する
  useEffect(() => {
    connectSocket(defaultSocketUrl);
    return () => disconnectSocket();
  }, []);

  return (
    <div id="stage" ref={containerRef}>
      <div className={`debug ${debugVisible ? "is-visible" : ""}`}>
        <div className="debug-title">Debug</div>
        <div className="debug-row">
          <span>Socket</span>
          <span className="debug-url">{defaultSocketUrl}</span>
        </div>
        <div className="debug-meter">
          <span>Low</span>
          <div className="debug-track">
            <div ref={debugLowRef} className="debug-bar" />
          </div>
        </div>
        <div className="debug-meter">
          <span>Mid</span>
          <div className="debug-track">
            <div ref={debugMidRef} className="debug-bar" />
          </div>
        </div>
        <div className="debug-meter">
          <span>High</span>
          <div className="debug-track">
            <div ref={debugHighRef} className="debug-bar" />
          </div>
        </div>
      </div>
    </div>
  );
};

export default Stage;
