let audio: AudioContext | undefined;

/** Two short notes. A browser plays them once the person has pressed something on the page. */
export function chime() {
  try {
    audio ??= new AudioContext();
    audio.resume().catch(() => undefined);
    for (const [index, pitch] of [880, 1175].entries()) {
      const start = audio.currentTime + index * 0.18;
      const note = audio.createOscillator();
      const volume = audio.createGain();
      note.frequency.value = pitch;
      volume.gain.setValueAtTime(0.25, start);
      volume.gain.exponentialRampToValueAtTime(0.001, start + 0.3);
      note.connect(volume).connect(audio.destination);
      note.start(start);
      note.stop(start + 0.3);
    }
  } catch {
    // Without sound the board still marks a new order.
    return;
  }
}
