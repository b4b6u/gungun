"use client";

import { useRef, useState, type PointerEvent as ReactPointerEvent } from "react";

type LevelKind = "brightness" | "volume";
type Edge = "left" | "right";
type Sensitivity = "low" | "medium" | "high";

const SENSITIVITY: Record<Sensitivity, number> = {
  low: 0.45,
  medium: 0.9,
  high: 1.8
};

type Drag = {
  pointerId: number;
  kind: LevelKind;
  edge: Edge;
  startY: number;
  startLevel: number;
  height: number;
};

function clamp(value: number) {
  return Math.min(100, Math.max(0, Math.round(value)));
}

function SunIcon() {
  return (
    <svg aria-hidden className="h-4 w-4" fill="none" viewBox="0 0 24 24" stroke="currentColor" strokeWidth="2">
      <circle cx="12" cy="12" r="4" />
      <path strokeLinecap="round" d="M12 2v2m0 16v2M4.93 4.93l1.41 1.41m11.32 11.32 1.41 1.41M2 12h2m16 0h2M4.93 19.07l1.41-1.41M17.66 6.34l1.41-1.41" />
    </svg>
  );
}

function SpeakerIcon() {
  return (
    <svg aria-hidden className="h-4 w-4" fill="none" viewBox="0 0 24 24" stroke="currentColor" strokeWidth="2">
      <path strokeLinecap="round" strokeLinejoin="round" d="M11 5 6 9H3v6h3l5 4V5Z" />
      <path strokeLinecap="round" d="M15.5 8.5a5 5 0 0 1 0 7m3-10a9 9 0 0 1 0 13" />
    </svg>
  );
}

export default function TouchpadDemo() {
  const [levels, setLevels] = useState({ brightness: 68, volume: 42 });
  const [swap, setSwap] = useState(false);
  const [sensitivity, setSensitivity] = useState<Sensitivity>("medium");
  const [near, setNear] = useState<Edge | null>(null);
  const [dragging, setDragging] = useState<LevelKind | null>(null);
  const [hud, setHud] = useState<{ kind: LevelKind; value: number }>({
    kind: "brightness",
    value: 68
  });
  const drag = useRef<Drag | null>(null);

  const leftKind: LevelKind = swap ? "volume" : "brightness";
  const rightKind: LevelKind = swap ? "brightness" : "volume";

  const setLevel = (kind: LevelKind, value: number) => {
    const next = clamp(value);
    setLevels((current) => ({ ...current, [kind]: next }));
    setHud({ kind, value: next });
  };

  const sideAt = (clientX: number, element: HTMLDivElement): Edge | null => {
    const rect = element.getBoundingClientRect();
    const position = (clientX - rect.left) / rect.width;
    if (position <= 0.18) return "left";
    if (position >= 0.82) return "right";
    return null;
  };

  const onPointerDown = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (event.button !== 0) return;
    const edge = sideAt(event.clientX, event.currentTarget);
    if (!edge) return;

    const kind = edge === "left" ? leftKind : rightKind;
    const rect = event.currentTarget.getBoundingClientRect();
    drag.current = {
      pointerId: event.pointerId,
      kind,
      edge,
      startY: event.clientY,
      startLevel: levels[kind],
      height: rect.height
    };
    try {
      event.currentTarget.setPointerCapture(event.pointerId);
    } catch {
      // Synthetic pointer events can arrive without an active hardware pointer.
    }
    setNear(edge);
    setDragging(kind);
    setHud({ kind, value: levels[kind] });
  };

  const onPointerMove = (event: ReactPointerEvent<HTMLDivElement>) => {
    const edge = sideAt(event.clientX, event.currentTarget);
    setNear(edge);

    const current = drag.current;
    if (!current || current.pointerId !== event.pointerId) return;
    event.preventDefault();

    const delta = ((current.startY - event.clientY) / Math.max(current.height, 1)) * 100 * SENSITIVITY[sensitivity];
    setLevel(current.kind, current.startLevel + delta);
  };

  const endDrag = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (drag.current?.pointerId === event.pointerId && event.currentTarget.hasPointerCapture(event.pointerId)) {
      event.currentTarget.releasePointerCapture(event.pointerId);
    }
    drag.current = null;
    setDragging(null);
    setNear(null);
  };

  return (
    <div className="sticker-card relative z-40 bg-paper p-5 sm:p-6">
      <div
        aria-label={`${hud.kind === "brightness" ? "Brightness" : "Volume"} ${hud.value} percent`}
        aria-live="polite"
        className="mx-auto flex w-full max-w-[310px] items-center gap-2.5 rounded-full border-2 border-ink bg-ink px-4 py-2 text-paper"
        role="status"
      >
        {hud.kind === "brightness" ? <SunIcon /> : <SpeakerIcon />}
        <span className="font-mono text-[9px] uppercase tracking-[0.12em]">
          {hud.kind === "brightness" ? "Brightness" : "Volume"}
        </span>
        <span className="ml-auto font-mono text-[12px] font-semibold">{hud.value}%</span>
        <span aria-hidden className="relative h-1 w-16 overflow-hidden rounded-full bg-paper/30">
          <span
            className="absolute inset-y-0 left-0 rounded-full bg-paper transition-[width] duration-75"
            style={{ width: `${hud.value}%` }}
          />
        </span>
      </div>

      <p className="m-0 mt-2 text-center font-mono text-[9px] uppercase tracking-[0.14em] text-inkSoft">
        Monochrome HUD · {dragging ? "live" : "last reading"}
      </p>

      <div
        aria-describedby="touchpad-hint"
        className="relative mx-auto mt-5 aspect-[1.55/1] w-full max-w-[520px] touch-none select-none overflow-hidden rounded-[24px] border-[3px] border-ink bg-paperDeep shadow-sticker"
        onPointerCancel={endDrag}
        onPointerDown={onPointerDown}
        onPointerLeave={() => {
          if (!drag.current) setNear(null);
        }}
        onPointerMove={onPointerMove}
        onPointerUp={endDrag}
      >
        <div className="pointer-events-none absolute inset-3 rounded-[17px] border-2 border-ink/15">
          <div
            className={`absolute inset-y-2 left-2 flex w-[16%] items-center justify-center rounded-[12px] border-2 border-ink px-2 text-center transition-colors ${
              near === "left" ? "bg-sun text-inkSolid" : "bg-paper text-ink"
            }`}
          >
            <span className="font-mono text-[9px] font-semibold uppercase leading-tight tracking-[0.1em]">
              {leftKind === "brightness" ? "Brightness" : "Volume"}
            </span>
          </div>

          <div
            className={`absolute inset-y-2 right-2 flex w-[16%] items-center justify-center rounded-[12px] border-2 border-ink px-2 text-center transition-colors ${
              near === "right" ? "bg-sun text-inkSolid" : "bg-paper text-ink"
            }`}
          >
            <span className="font-mono text-[9px] font-semibold uppercase leading-tight tracking-[0.1em]">
              {rightKind === "brightness" ? "Brightness" : "Volume"}
            </span>
          </div>

          <div className="absolute inset-y-2 left-[20%] right-[20%] flex flex-col items-center justify-center gap-2 text-center">
            <span className="font-display text-[20px] uppercase leading-none">Slide an edge</span>
            <span className="max-w-[180px] text-[11px] leading-relaxed text-inkSoft">
              {dragging ? "Drag up to raise, down to lower." : "Start inside a shaded band, then drag vertically."}
            </span>
          </div>
        </div>

        <div className="pointer-events-none absolute bottom-2 left-0 right-0 text-center font-mono text-[8px] uppercase tracking-[0.16em] text-inkSoft">
          Precision touchpad surface
        </div>
      </div>

      <p className="m-0 mt-2 text-center text-[10.5px] leading-relaxed text-inkSoft" id="touchpad-hint">
        Edge zones are exaggerated in this demo. The real band is configurable from 5–20% of the pad.
      </p>

      <div className="mt-5 grid gap-4 border-t-2 border-ink/15 pt-4 sm:grid-cols-2">
        <div className="flex flex-col gap-2">
          <button
            aria-pressed={swap}
            className={`inline-flex min-h-10 items-center justify-between rounded-full border-2 border-ink px-3 text-[10px] font-bold uppercase tracking-[0.1em] transition-colors ${
              swap ? "bg-ink text-paper" : "bg-paper text-ink hover:bg-paperDeep"
            }`}
            onClick={() => setSwap((current) => !current)}
            type="button"
          >
            Swap edges
            <span className={`ml-2 h-2.5 w-2.5 rounded-full border border-current ${swap ? "bg-current" : ""}`} />
          </button>

          <label className="flex items-center justify-between gap-3 rounded-full border-2 border-ink bg-paper px-3 py-2 text-[10px] font-bold uppercase tracking-[0.1em] text-ink">
            Sensitivity
            <select
              className="rounded-md border-2 border-ink bg-paper px-1.5 py-1 font-mono text-[10px] uppercase tracking-[0.06em] text-ink"
              onChange={(event) => setSensitivity(event.target.value as Sensitivity)}
              value={sensitivity}
            >
              <option value="low">Low</option>
              <option value="medium">Medium</option>
              <option value="high">High</option>
            </select>
          </label>
        </div>

        <div className="grid gap-3">
          <label className="grid gap-1 text-[10px] font-bold uppercase tracking-[0.1em] text-ink">
            <span className="flex justify-between gap-2">
              Brightness <span className="font-mono">{levels.brightness}%</span>
            </span>
            <input
              aria-label="Brightness"
              className="accent-orange"
              max="100"
              min="0"
              onChange={(event) => setLevel("brightness", Number(event.target.value))}
              type="range"
              value={levels.brightness}
            />
          </label>
          <label className="grid gap-1 text-[10px] font-bold uppercase tracking-[0.1em] text-ink">
            <span className="flex justify-between gap-2">
              Volume <span className="font-mono">{levels.volume}%</span>
            </span>
            <input
              aria-label="Volume"
              className="accent-orange"
              max="100"
              min="0"
              onChange={(event) => setLevel("volume", Number(event.target.value))}
              type="range"
              value={levels.volume}
            />
          </label>
        </div>
      </div>
    </div>
  );
}
