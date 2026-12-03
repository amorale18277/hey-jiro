import collections
import json
import os
import queue
import re
import sys
import threading
import time
import unicodedata

import numpy as np
import sounddevice as sd
import speech_recognition as sr


SAMPLE_RATE = 16000
BLOCK_MS = 50
BLOCK_SIZE = int(SAMPLE_RATE * BLOCK_MS / 1000)  # 800 samples = 50 ms
PRE_ROLL_BLOCKS = 7          # 350 ms before speech starts
SILENCE_END_BLOCKS = 11      # 550 ms silence ends utterance
MIN_SPEECH_BLOCKS = 5        # 250 ms minimum speech
MAX_SPEECH_BLOCKS = 56       # 2.8 s maximum wake-word utterance

GREETINGS = {"hey", "hi", "oye", "hola", "ey", "ei", "ay", "hay", "ai", "ok", "okay"}
TARGET_VARIANTS = {
    "jiro", "giro", "yiro", "hero", "hiro", "shiro", "chiro",
    "gira", "jira", "yira", "guiro", "kiro", "siro", "tiro", "ciro",
    "egiro", "ijiro", "eyjiro", "heyjiro", "hijiro", "oyejero", "jiro."
}


def emit(tag: str, message: str) -> None:
    sys.stdout.write(f"{tag}:{message}\n")
    sys.stdout.flush()


def normalize_text(text: str) -> str:
    text = text.lower().strip()
    nfkd = unicodedata.normalize("NFD", text)
    no_accents = "".join(ch for ch in nfkd if unicodedata.category(ch) != "Mn")
    cleaned = re.sub(r"[^a-z0-9\s]", " ", no_accents)
    return re.sub(r"\s+", " ", cleaned).strip()


def matches_wake_word(transcript: str, configured_phrases: list[str]) -> bool:
    norm = normalize_text(transcript)
    if not norm:
        return False

    for phrase in configured_phrases:
        p = normalize_text(phrase)
        if p and p in norm:
            return True

    tokens = norm.split()
    if not tokens:
        return False

    # Direct single-token phonetic merges like "egiro" or "heyjiro"
    for tok in tokens:
        if tok in {"egiro", "ijiro", "eyjiro", "heyjiro", "hijiro", "egiro"}:
            return True

    # Greeting + Jiro-like token within 1 word distance
    for i, tok in enumerate(tokens):
        if tok in GREETINGS:
            window = tokens[i + 1 : i + 3]
            for nxt in window:
                if nxt in TARGET_VARIANTS or nxt.startswith("jir") or nxt.startswith("gir"):
                    return True

    return False


def load_config(config_path: str) -> dict:
    defaults = {
        "wakePhrases": [
            "Hey Jiro", "Hi Jiro", "Oye Jiro", "Hola Jiro",
            "Hey Giro", "Hi Giro", "Oye Giro", "Hola Giro",
            "Ei Jiro", "Ay Jiro", "Jiro activa voz", "Jiro modo voz"
        ],
        "language": "es-ES",
        "cooldownSeconds": 10,
    }
    try:
        if os.path.exists(config_path):
            with open(config_path, "r", encoding="utf-8") as f:
                data = json.load(f)
            if isinstance(data, dict):
                defaults.update(data)
    except Exception as exc:
        emit("WARN", f"No se pudo leer config.json ({exc}); usando valores por defecto.")

    if not defaults.get("language"):
        defaults["language"] = "es-ES"
    return defaults


def run_self_test(config: dict) -> int:
    phrases = config.get("wakePhrases") or []
    samples = ["Hey Jiro", "Hi Jiro", "oye giro", "hola yiro", "ey jiro"]
    for s in samples:
        if not matches_wake_word(s, phrases):
            emit("ERROR", f"Fallo en prueba de coincidencia para '{s}'")
            return 2
    if matches_wake_word("hoy hace buen clima en la ciudad", phrases):
        emit("ERROR", "Falso positivo en frase normal")
        return 3
    devices = sd.query_devices()
    default_in = sd.default.device[0]
    emit("INFO", f"Self-test Python OK: SpeechRecognition {sr.__version__}, sounddevice {sd.__version__}, dispositivo de entrada={default_in} ({len(devices)} dispositivos).")
    return 0


def main() -> int:
    base_dir = os.path.dirname(os.path.abspath(__file__))
    config_path = os.path.join(base_dir, "config.json")
    config = load_config(config_path)

    if "--self-test" in sys.argv:
        return run_self_test(config)

    phrases = config.get("wakePhrases") or []
    language = str(config.get("language") or "es-ES")
    cooldown = max(1, int(config.get("cooldownSeconds") or 10))

    recognizer = sr.Recognizer()
    audio_queue: queue.Queue[bytes] = queue.Queue(maxsize=4)
    stop_event = threading.Event()
    last_trigger = [0.0]

    def recognition_worker() -> None:
        while not stop_event.is_set():
            try:
                pcm_bytes = audio_queue.get(timeout=0.3)
            except queue.Empty:
                continue

            try:
                audio_data = sr.AudioData(pcm_bytes, SAMPLE_RATE, 2)
                text = recognizer.recognize_google(audio_data, language=language)
                if not text:
                    continue
                emit("HEARD", text)
                if matches_wake_word(text, phrases):
                    now = time.monotonic()
                    elapsed = now - last_trigger[0]
                    if elapsed < cooldown:
                        emit("INFO", f"En periodo de espera ({elapsed:.1f}s / {cooldown}s). Se ignora duplicado.")
                    else:
                        last_trigger[0] = now
                        emit("WAKE", text)
            except sr.UnknownValueError:
                pass
            except sr.RequestError as req_err:
                emit("WARN", f"Error temporal del servicio de reconocimiento: {req_err}")
                time.sleep(1.0)
            except Exception as exc:
                emit("WARN", f"Error procesando audio: {exc}")

    worker_thread = threading.Thread(target=recognition_worker, daemon=True)
    worker_thread.start()

    pre_roll: collections.deque[np.ndarray] = collections.deque(maxlen=PRE_ROLL_BLOCKS)
    speech_chunks: list[np.ndarray] = []
    in_speech = False
    silence_blocks = 0

    noise_samples: list[float] = []
    noise_floor = 250.0
    calibrated = False
    calibration_blocks = 12  # ~600 ms

    def flush_utterance() -> None:
        nonlocal speech_chunks, in_speech, silence_blocks
        if len(speech_chunks) >= MIN_SPEECH_BLOCKS:
            pcm = np.concatenate(speech_chunks).astype(np.int16).tobytes()
            try:
                audio_queue.put_nowait(pcm)
            except queue.Full:
                try:
                    audio_queue.get_nowait()
                    audio_queue.put_nowait(pcm)
                except Exception:
                    pass
        speech_chunks = []
        in_speech = False
        silence_blocks = 0

    def audio_callback(indata, frames, time_info, status) -> None:
        nonlocal noise_floor, calibrated, in_speech, silence_blocks
        chunk = indata[:, 0].copy()
        rms = float(np.sqrt(np.mean(chunk.astype(np.float32) ** 2)))

        if not calibrated:
            noise_samples.append(rms)
            pre_roll.append(chunk)
            if len(noise_samples) >= calibration_blocks:
                median_noise = float(np.median(noise_samples))
                noise_floor = max(120.0, min(median_noise, 2500.0))
                calibrated = True
                emit("READY", f"Micrófono Win32 activo en segundo plano (idioma={language}, piso_ruido={noise_floor:.0f})")
            return

        threshold = max(260.0, noise_floor * 2.4)

        if not in_speech:
            pre_roll.append(chunk)
            if rms > threshold:
                in_speech = True
                silence_blocks = 0
                speech_chunks.extend(pre_roll)
            else:
                # Slowly adapt ambient noise floor when silent
                noise_floor = 0.985 * noise_floor + 0.015 * max(80.0, min(rms, 2500.0))
        else:
            speech_chunks.append(chunk)
            if rms > threshold * 0.72:
                silence_blocks = 0
            else:
                silence_blocks += 1

            if silence_blocks >= SILENCE_END_BLOCKS or len(speech_chunks) >= MAX_SPEECH_BLOCKS:
                flush_utterance()

    try:
        with sd.InputStream(
            samplerate=SAMPLE_RATE,
            channels=1,
            dtype="int16",
            blocksize=BLOCK_SIZE,
            callback=audio_callback,
        ):
            emit("INFO", "Flujo de micrófono Win32 abierto; calibrando ruido ambiente...")
            while not stop_event.is_set():
                time.sleep(0.25)
    except KeyboardInterrupt:
        pass
    except Exception as exc:
        emit("ERROR", f"No se pudo abrir el micrófono Win32: {exc}")
        return 1
    finally:
        stop_event.set()
    return 0


if __name__ == "__main__":
    sys.exit(main())
