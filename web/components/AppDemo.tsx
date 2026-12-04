"use client";

/**
 * Fig. 01 — a playable model of the current Gungun workspace.
 *
 * The window is drawn on a fixed internal canvas and scaled as one piece, so the four-card
 * proportions stay true at every width. The cards keep the pastel palette from the shipped
 * default; there is no theme picker in this demo.
 *
 * Every control below changes local React state only. Nothing is persisted or sent.
 */

import { useEffect, useMemo, useRef, useState, type CSSProperties } from "react";

const C = {
  shell: "#000000",
  shellText: "#F4E9D0",
  shellMuted: "#C9C5B8",
  track: "#1C1F24",
  active: "#3B424B",
  mint: "#9CC3A6",
  lilac: "#B8A9E0",
  butter: "#DFDC7A",
  sky: "#9CC1DF",
  ink: "#1B241C",
  inkMuted: "#2A3A2E",
  inkFaint: "rgba(27,36,28,0.28)",
  row: "rgba(255,255,255,0.62)",
  chip: "rgba(255,255,255,0.55)",
  chipActive: "#F4E9D0",
  trackDark: "rgba(23,37,30,0.18)",
  linked: "#1F4D37",
  glass: "rgba(255,255,255,0.07)",
  glassLine: "rgba(244,233,208,0.22)"
};

const FONT = '"Segoe UI Variable Text","Segoe UI Variable","Segoe UI",system-ui,sans-serif';
const MONO = 'Consolas,"Cascadia Mono",ui-monospace,monospace';
const MARK = "/Gungun/Assets/gungun-mark.scale-400.png";

const WIDTH = 1000;
const HEIGHT = 340;
const CARD_W = 239;
const GAP = 8;
const DEFAULT_MINUTES = 25;
const MIN_SCALE = 0.78;

type Task = { id: number; title: string; done: boolean; meta: string };
type View = "Workspace" | "Week" | "Insights" | "Clips" | "EndOfDay" | "Settings";
type TaskFilter = "open" | "done" | "noEstimate";
type InsightMode = "Tasks" | "Focus";

const SEED: Task[] = [
  { id: 1, title: "Send the deck to Priya", done: false, meta: "Due Fri 14 Nov · 17:00" },
  { id: 2, title: "Book the studio for Thursday", done: false, meta: "Added Tue 11 Nov" },
  { id: 3, title: "Clear the inbox", done: true, meta: "Completed" },
  { id: 4, title: "Pick a title for the launch note", done: false, meta: "Due Fri 14 Nov · 17:00" }
];

const AGENDA = [
  { range: "09:30", title: "Stand-up", where: "Meet · 15 min" },
  { range: "11:00", title: "Design review", where: "Studio · 45 min" },
  { range: "14:30", title: "Ship the release", where: "Deep work · 90 min" }
];

const CLIPS = [
  { kind: "Text", title: "Invoice ref for the studio", body: "STUDIO-2026-118 · paid in full" },
  { kind: "Link", title: "The talk from last spring", body: "youtube.com/watch?v=hum-bird" },
  { kind: "Text", title: "A line worth keeping", body: "Attention darts; it does not land." },
  { kind: "Screenshot", title: "The chart, before I changed it", body: "PNG · 2.1 MB · OCR: 14 words" }
];

const WEEK_DAYS = ["Sat", "Sun", "Mon", "Tue", "Wed", "Thu", "Fri"];
const WEEK_DATES = ["28", "29", "30", "1", "2", "3", "4"];
const INSIGHT_TASKS = [2, 4, 1, 5, 3, 6, 4];
const INSIGHT_FOCUS = [45, 80, 30, 110, 60, 95, 25];
const HOURS = ["6 AM", "7 AM", "8 AM", "9 AM", "10 AM"];

const mmss = (total: number) =>
  `${Math.floor(total / 60).toString().padStart(2, "0")}:${(total % 60).toString().padStart(2, "0")}`;

/** Dot-matrix digits for the focus countdown, like the real timer face. */
const DOT_DIGITS: Record<string, string[]> = {
  "0": ["111", "101", "101", "101", "111"],
  "1": ["010", "110", "010", "010", "111"],
  "2": ["111", "001", "111", "100", "111"],
  "3": ["111", "001", "111", "001", "111"],
  "4": ["101", "101", "111", "001", "001"],
  "5": ["111", "100", "111", "001", "111"],
  "6": ["111", "100", "111", "101", "111"],
  "7": ["111", "001", "001", "010", "010"],
  "8": ["111", "101", "111", "101", "111"],
  "9": ["111", "101", "111", "001", "111"],
  ":": ["0", "1", "0", "1", "0"]
};

function DotTimer({ text }: { text: string }) {
  const d = 6;
  const g = 3;
  return (
    <div style={{ display: "flex", alignItems: "center", gap: 7 }} aria-label={text} role="timer">
      {text.split("").map((ch, i) => {
        const rows = DOT_DIGITS[ch] ?? DOT_DIGITS["0"];
        const cols = rows[0].length;
        return (
          <span
            key={i}
            style={{
              display: "grid",
              gridTemplateColumns: `repeat(${cols}, ${d}px)`,
              gap: g,
              width: cols * d + (cols - 1) * g
            }}
          >
            {rows.flatMap((row, r) =>
              row.split("").map((cell, c) => (
                <span
                  key={`${r}-${c}`}
                  style={{
                    width: d,
                    height: d,
                    borderRadius: d / 2,
                    background: cell === "1" ? C.ink : C.inkFaint
                  }}
                />
              ))
            )}
          </span>
        );
      })}
    </div>
  );
}

const meta: CSSProperties = {
  fontFamily: FONT,
  fontSize: 12,
  fontWeight: 600,
  letterSpacing: "0.08em",
  color: C.inkMuted,
  whiteSpace: "nowrap",
  overflow: "hidden",
  textOverflow: "ellipsis"
};

const cardStyle = (background: string): CSSProperties => ({
  position: "relative",
  width: CARD_W,
  flex: "0 0 auto",
  borderRadius: 18,
  padding: "10px 13px",
  background,
  display: "flex",
  flexDirection: "column",
  rowGap: 6,
  overflow: "hidden",
  color: C.ink,
  fontFamily: FONT,
  textAlign: "left"
});

const darkCard = (flex: string): CSSProperties => ({
  flex,
  minWidth: 0,
  borderRadius: 16,
  padding: "10px 12px",
  background: C.glass,
  border: `1px solid ${C.glassLine}`,
  color: C.shellText,
  fontFamily: FONT,
  display: "flex",
  flexDirection: "column",
  gap: 6,
  overflow: "hidden"
});

function SettingRow({ label, value }: { label: string; value: string }) {
  return (
    <div
      style={{
        display: "flex",
        alignItems: "center",
        justifyContent: "space-between",
        gap: 10,
        padding: "7px 9px",
        borderRadius: 8,
        background: "rgba(255,255,255,0.055)"
      }}
    >
      <span style={{ color: C.shellMuted, fontSize: 12, fontWeight: 600 }}>{label}</span>
      <span
        style={{
          color: C.shellText,
          fontSize: 12,
          fontWeight: 600,
          textAlign: "right",
          overflow: "hidden",
          textOverflow: "ellipsis",
          whiteSpace: "nowrap"
        }}
      >
        {value}
      </span>
    </div>
  );
}

function DayStepper({ label, onStep }: { label: string; onStep: (delta: number) => void }) {
  return (
    <span style={{ marginLeft: "auto", display: "flex", alignItems: "center", gap: 4, ...meta, letterSpacing: 0 }}>
      <button
        aria-label="Previous day"
        className="card-control"
        onClick={() => onStep(-1)}
        style={{ border: "none", background: "transparent", color: C.inkMuted, cursor: "pointer", fontSize: 12 }}
        type="button"
      >
        ‹
      </button>
      {label}
      <button
        aria-label="Next day"
        className="card-control"
        onClick={() => onStep(1)}
        style={{ border: "none", background: "transparent", color: C.inkMuted, cursor: "pointer", fontSize: 12 }}
        type="button"
      >
        ›
      </button>
    </span>
  );
}

export default function AppDemo() {
  const wrapRef = useRef<HTMLDivElement>(null);
  const saveTimer = useRef<number | null>(null);
  const nextId = useRef(100);
  const [scale, setScale] = useState(1);

  const [view, setView] = useState<View>("Workspace");
  const [collapsed, setCollapsed] = useState(false);
  const [doze, setDoze] = useState(false);
  const [shelf, setShelf] = useState(false);
  const [dayIndex, setDayIndex] = useState(2);
  const [weekOffset, setWeekOffset] = useState(0);
  const [tasks, setTasks] = useState<Task[]>(SEED);
  const [filter, setFilter] = useState<TaskFilter>("open");
  const [draft, setDraft] = useState("");
  const [dueChip, setDueChip] = useState<string | null>(null);
  const [listening, setListening] = useState(false);
  const [note, setNote] = useState("Think on paper. Ctrl + Enter turns a line into a task.");
  const [saveState, setSaveState] = useState<"saved" | "saving">("saved");
  const [minutes, setMinutes] = useState(DEFAULT_MINUTES);
  const [seconds, setSeconds] = useState(DEFAULT_MINUTES * 60);
  const [running, setRunning] = useState(false);
  const [bells, setBells] = useState<number[]>([]);
  const [linked, setLinked] = useState(false);
  const [insight, setInsight] = useState<InsightMode>("Tasks");
  const [copied, setCopied] = useState<string | null>(null);
  const [journal, setJournal] = useState("");
  const [journalLines, setJournalLines] = useState<string[]>(["The deck went out before lunch."]);
  const [carried, setCarried] = useState(0);
  const [weekCols, setWeekCols] = useState<Record<string, string[]>>({
    Inbox: ["Renew the railcard", "Ask about Friday"],
    Today: ["Send the deck to Priya"],
    Tomorrow: ["Studio at 10:00"],
    Sunday: ["Long walk, no phone"]
  });

  useEffect(() => {
    const element = wrapRef.current;
    if (!element) return;

    const measure = () => setScale(Math.max(MIN_SCALE, Math.min(1, element.clientWidth / WIDTH)));
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  useEffect(() => {
    if (!running) return;
    const id = window.setInterval(() => setSeconds((value) => Math.max(0, value - 1)), 1000);
    return () => window.clearInterval(id);
  }, [running]);

  useEffect(() => {
    if (seconds === 0) setRunning(false);
  }, [seconds]);

  useEffect(
    () => () => {
      if (saveTimer.current !== null) window.clearTimeout(saveTimer.current);
    },
    []
  );

  const open = tasks.filter((task) => !task.done);
  const done = tasks.length - open.length;
  const visible =
    filter === "done"
      ? tasks.filter((task) => task.done)
      : filter === "noEstimate"
        ? open.filter((task) => !task.meta.includes("Due"))
        : open;
  const focusTitle = open[0]?.title ?? "Focus session";
  const words = useMemo(() => note.trim().split(/\s+/).filter(Boolean).length, [note]);
  const dayLabels = ["Dec 2", "Dec 3", "Dec 4", "Dec 5", "Dec 6"];
  const dayLabel = dayLabels[Math.min(dayLabels.length - 1, Math.max(0, dayIndex))];

  const addTask = (title: string, noteMeta = "Added just now") => {
    const clean = title.trim();
    if (!clean) return;
    const metaLine = dueChip ? `${dueChip} · ${noteMeta}` : noteMeta;
    setTasks((list) => [{ id: nextId.current++, title: clean, done: false, meta: metaLine }, ...list]);
    setFilter("open");
  };

  const addDraft = () => {
    addTask(draft);
    setDraft("");
    setDueChip(null);
  };

  const toggle = (id: number) =>
    setTasks((list) =>
      list.map((task) =>
        task.id === id ? { ...task, done: !task.done, meta: task.done ? "Added today" : "Completed" } : task
      )
    );

  const moveTask = (id: number, direction: -1 | 1) =>
    setTasks((list) => {
      const index = list.findIndex((task) => task.id === id);
      const target = index + direction;
      if (index < 0 || target < 0 || target >= list.length) return list;
      const next = [...list];
      [next[index], next[target]] = [next[target], next[index]];
      return next;
    });

  const clearDone = () => {
    setTasks((list) => list.filter((task) => !task.done));
    setFilter("open");
  };

  const changeNote = (value: string) => {
    setNote(value);
    setSaveState("saving");
    if (saveTimer.current !== null) window.clearTimeout(saveTimer.current);
    saveTimer.current = window.setTimeout(() => setSaveState("saved"), 700);
  };

  const liftLine = (caret: number) => {
    const lineStart = note.lastIndexOf("\n", caret - 1) + 1;
    const foundEnd = note.indexOf("\n", caret);
    const lineEnd = foundEnd === -1 ? note.length : foundEnd;
    const line = note.slice(lineStart, lineEnd).trim();
    if (!line) return;

    addTask(line, "Lifted from Notepad");
    const next = (note.slice(0, lineStart) + note.slice(lineEnd)).replace(/\n{3,}/g, "\n\n").replace(/^\n+|\n+$/g, "");
    setNote(next);
    setSaveState("saved");
    if (saveTimer.current !== null) window.clearTimeout(saveTimer.current);
  };

  const toggleTimer = () => {
    if (seconds === 0) {
      setSeconds(minutes * 60);
      setRunning(true);
      return;
    }
    setRunning((value) => !value);
  };

  const resetTimer = () => {
    setMinutes(DEFAULT_MINUTES);
    setSeconds(DEFAULT_MINUTES * 60);
    setRunning(false);
  };

  const adjustTime = (amount: number) => {
    setMinutes((value) => Math.max(1, Math.min(120, value + amount)));
    setSeconds((value) => Math.max(0, Math.min(120 * 60, value + amount * 60)));
  };

  const copyClip = (title: string, body: string) => {
    try {
      void navigator.clipboard?.writeText(body);
    } catch {
      /* clipboard unavailable in this context */
    }
    setCopied(title);
    window.setTimeout(() => setCopied((current) => (current === title ? null : current)), 1500);
  };

  const addJournal = () => {
    const clean = journal.trim();
    if (!clean) return;
    setJournalLines((lines) => [...lines, clean]);
    setJournal("");
  };

  const carryOpen = () => {
    setCarried((count) => count + open.length);
    setTasks((list) => list.filter((task) => task.done));
  };

  const insightData = insight === "Tasks" ? INSIGHT_TASKS : INSIGHT_FOCUS;
  const insightMax = Math.max(...insightData);

  return (
    <div ref={wrapRef} className="gungun-demo" style={{ width: "100%" }}>
      <style>{`
        .gungun-demo button,
        .gungun-demo input,
        .gungun-demo textarea { font-family: inherit; }
        .gungun-demo button:focus-visible,
        .gungun-demo input:focus-visible,
        .gungun-demo textarea:focus-visible {
          outline: 2px solid ${C.shellText};
          outline-offset: 2px;
        }
        .gungun-demo .card-control:focus-visible { outline-color: ${C.ink}; }
      `}</style>

      <div style={{ overflowX: "auto", overflowY: "hidden", borderRadius: 26 * scale }}>
        <div
          style={{
            position: "relative",
            width: WIDTH * scale,
            height: (collapsed ? 40 : HEIGHT) * scale,
            transition: "height 160ms ease"
          }}
        >
          <div
            style={{
              width: WIDTH,
              height: collapsed ? 40 : HEIGHT,
              transform: `scale(${scale})`,
              transformOrigin: "top left",
              position: "absolute",
              top: 0,
              left: 0
            }}
          >
            {collapsed ? (
              <button
                aria-label="Open the Gungun workspace demo"
                className="demo-shell-control"
                onClick={() => setCollapsed(false)}
                style={{
                  width: 200,
                  height: 30,
                  margin: "0 auto",
                  borderRadius: 15,
                  background: C.shell,
                  border: `1px solid ${C.shellMuted}`,
                  padding: "0 12px",
                  display: "flex",
                  alignItems: "center",
                  gap: 8,
                  color: C.shellText,
                  fontFamily: FONT,
                  fontSize: 12,
                  cursor: "pointer"
                }}
                type="button"
              >
                <img alt="" src={MARK} style={{ width: 20, height: 20, borderRadius: 5 }} />
                <span style={{ fontWeight: 600 }}>Gungun</span>
                <span style={{ marginLeft: "auto", fontSize: 12, fontFamily: MONO, color: C.shellMuted }}>
                  {mmss(seconds)}
                </span>
              </button>
            ) : (
              <div
                aria-label="Interactive Gungun workspace demo"
                role="region"
                style={{
                  width: WIDTH,
                  height: HEIGHT,
                  borderRadius: 26,
                  background: C.shell,
                  padding: 10,
                  display: "flex",
                  flexDirection: "column",
                  gap: GAP,
                  fontFamily: FONT
                }}
              >
                {/* Top bar */}
                <div
                  style={{
                    height: 34,
                    padding: "0 2px 0 6px",
                    display: "flex",
                    alignItems: "center",
                    columnGap: 8
                  }}
                >
                  <img alt="Gungun" src={MARK} style={{ width: 30, height: 30, borderRadius: 8 }} />
                  <span style={{ fontSize: 16, fontWeight: 600, color: C.shellText }}>Gungun</span>

                  <div style={{ display: "flex", alignItems: "center", gap: 4, marginLeft: 6 }}>
                    <button
                      aria-label="Open Clips"
                      aria-pressed={view === "Clips"}
                      className="demo-shell-control"
                      onClick={() => setView("Clips")}
                      style={{
                        width: 26,
                        height: 26,
                        borderRadius: 13,
                        border: `1px solid ${view === "Clips" ? C.shellText : C.shellMuted}`,
                        background: view === "Clips" ? C.active : "transparent",
                        color: C.shellMuted,
                        fontSize: 13,
                        cursor: "pointer"
                      }}
                      title="Clips"
                      type="button"
                    >
                      ⌘
                    </button>
                    <button
                      aria-label="Toggle doze"
                      aria-pressed={doze}
                      className="demo-shell-control"
                      onClick={() => setDoze((value) => !value)}
                      style={{
                        width: 26,
                        height: 26,
                        borderRadius: 13,
                        border: `1px solid ${doze ? C.shellText : C.shellMuted}`,
                        background: doze ? C.active : "transparent",
                        color: C.shellMuted,
                        fontSize: 11,
                        fontWeight: 700,
                        cursor: "pointer"
                      }}
                      title="Doze"
                      type="button"
                    >
                      z²
                    </button>
                    <button
                      aria-label="Toggle shelf"
                      aria-pressed={shelf}
                      className="demo-shell-control"
                      onClick={() => setShelf((value) => !value)}
                      style={{
                        width: 26,
                        height: 26,
                        borderRadius: 13,
                        border: `1px solid ${shelf ? C.shellText : C.shellMuted}`,
                        background: shelf ? C.active : "transparent",
                        color: C.shellMuted,
                        fontSize: 13,
                        cursor: "pointer"
                      }}
                      title="Shelf"
                      type="button"
                    >
                      ▤
                    </button>
                    <button
                      aria-label="Open End of day wrap-up"
                      aria-pressed={view === "EndOfDay"}
                      className="demo-shell-control"
                      onClick={() => setView("EndOfDay")}
                      style={{
                        height: 26,
                        borderRadius: 13,
                        border: `1px solid ${view === "EndOfDay" ? C.shellText : C.shellMuted}`,
                        background: view === "EndOfDay" ? C.active : "transparent",
                        color: C.shellMuted,
                        fontSize: 11,
                        fontWeight: 600,
                        padding: "0 9px",
                        cursor: "pointer"
                      }}
                      type="button"
                    >
                      ☾ Wrap up
                    </button>
                  </div>

                  <div
                    aria-label="Demo views"
                    role="tablist"
                    style={{
                      marginLeft: "auto",
                      display: "flex",
                      alignItems: "center",
                      gap: 2,
                      background: C.track,
                      borderRadius: 12,
                      padding: 3
                    }}
                  >
                    {(["Workspace", "Week", "Insights"] as View[]).map((name) => (
                      <button
                        aria-selected={view === name}
                        key={name}
                        onClick={() => setView(name)}
                        role="tab"
                        style={{
                          padding: "4px 9px",
                          borderRadius: 9,
                          border: `1px solid ${view === name ? C.shellMuted : "#6F6A61"}`,
                          background: view === name ? C.active : "transparent",
                          color: view === name ? C.shellText : C.shellMuted,
                          fontFamily: FONT,
                          fontSize: 12,
                          fontWeight: 600,
                          cursor: "pointer"
                        }}
                        type="button"
                      >
                        {name}
                      </button>
                    ))}
                  </div>

                  <div aria-label="Microphone and camera status (read-only)" style={{ display: "flex", gap: 4 }}>
                    <span
                      aria-hidden
                      style={{ color: C.shellMuted, fontSize: 13, opacity: 0.75 }}
                      title="Microphone: not in use (read-only in this demo)"
                    >
                      🎙̸
                    </span>
                    <span
                      aria-hidden
                      style={{ color: C.shellMuted, fontSize: 13, opacity: 0.75 }}
                      title="Camera: not in use (read-only in this demo)"
                    >
                      📷̸
                    </span>
                  </div>

                  <button
                    aria-label="Report a bug (demo)"
                    className="demo-shell-control"
                    style={{
                      width: 26,
                      height: 26,
                      borderRadius: 13,
                      border: `1px solid ${C.shellMuted}`,
                      background: "transparent",
                      color: C.shellMuted,
                      fontSize: 12,
                      cursor: "pointer"
                    }}
                    title="Report a bug"
                    type="button"
                  >
                    🐛
                  </button>
                  <button
                    aria-label="Open Settings"
                    aria-pressed={view === "Settings"}
                    className="demo-shell-control"
                    onClick={() => setView("Settings")}
                    style={{
                      width: 26,
                      height: 26,
                      borderRadius: 13,
                      border: `1px solid ${view === "Settings" ? C.shellText : C.shellMuted}`,
                      background: view === "Settings" ? C.active : "transparent",
                      color: C.shellMuted,
                      fontSize: 13,
                      cursor: "pointer"
                    }}
                    type="button"
                  >
                    ⚙
                  </button>
                  <button
                    aria-label="Fold the demo to the notch pill"
                    className="demo-shell-control"
                    onClick={() => setCollapsed(true)}
                    style={{
                      width: 26,
                      height: 26,
                      borderRadius: 13,
                      border: `1px solid ${C.shellMuted}`,
                      background: "transparent",
                      color: C.shellMuted,
                      fontSize: 15,
                      lineHeight: 1,
                      cursor: "pointer"
                    }}
                    type="button"
                  >
                    ×
                  </button>
                </div>

                {shelf && (
                  <div
                    aria-label="File shelf (demo)"
                    style={{
                      borderRadius: 10,
                      border: `1px dashed ${C.shellMuted}`,
                      padding: "4px 10px",
                      color: C.shellMuted,
                      fontSize: 12,
                      display: "flex",
                      gap: 8,
                      alignItems: "center"
                    }}
                  >
                    <span style={{ fontWeight: 600 }}>Shelf</span>
                    <span>Drop a file at the top edge to hold a reference to it.</span>
                  </div>
                )}

                {view === "Workspace" && (
                  <div style={{ display: "flex", columnGap: GAP, flex: 1, minHeight: 0 }}>
                    {/* Tasks */}
                    <div style={cardStyle(C.mint)}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>
                          ≡
                        </span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Today&rsquo;s tasks</span>
                        <DayStepper label={dayLabel} onStep={(d) => setDayIndex((i) => Math.min(4, Math.max(0, i + d)))} />
                      </div>

                      <div style={{ display: "flex", alignItems: "center", gap: 5 }}>
                        {(
                          [
                            { key: "open", label: `To do ${open.length}` },
                            { key: "done", label: `Completed ${done}` },
                            { key: "noEstimate", label: "No estimates" }
                          ] as { key: TaskFilter; label: string }[]
                        ).map((pill) => (
                          <button
                            aria-pressed={filter === pill.key}
                            className="card-control"
                            key={pill.key}
                            onClick={() => setFilter(pill.key)}
                            style={{
                              padding: "3px 8px",
                              borderRadius: 8,
                              border: `1px solid ${C.ink}`,
                              background: filter === pill.key ? C.chipActive : C.chip,
                              color: C.ink,
                              fontFamily: FONT,
                              fontSize: 12,
                              fontWeight: 600,
                              cursor: "pointer"
                            }}
                            type="button"
                          >
                            {pill.label}
                          </button>
                        ))}
                        {filter === "done" && (
                          <button
                            aria-label="Clear completed tasks"
                            className="card-control"
                            disabled={done === 0}
                            onClick={clearDone}
                            style={{
                              marginLeft: "auto",
                              padding: "3px 0",
                              border: "none",
                              background: "transparent",
                              color: C.inkMuted,
                              fontFamily: FONT,
                              fontSize: 12,
                              fontWeight: 600,
                              cursor: done === 0 ? "default" : "pointer"
                            }}
                            type="button"
                          >
                            Clear
                          </button>
                        )}
                      </div>

                      <div style={{ flex: 1, minHeight: 0, overflow: "hidden", display: "flex", flexDirection: "column", gap: 3 }}>
                        {visible.length === 0 ? (
                          <div style={{ ...meta, paddingTop: 8, whiteSpace: "normal", lineHeight: 1.5 }}>
                            The hummingbird is resting. Add the next thing that matters.
                          </div>
                        ) : (
                          visible.map((task) => (
                            <div key={task.id}>
                              <div
                                style={{
                                  display: "flex",
                                  alignItems: "flex-start",
                                  columnGap: 7,
                                  padding: "5px 7px",
                                  borderRadius: 9,
                                  background: C.row
                                }}
                              >
                                <button
                                  aria-label={task.done ? `Reopen ${task.title}` : `Complete ${task.title}`}
                                  aria-pressed={task.done}
                                  className="card-control"
                                  onClick={() => toggle(task.id)}
                                  style={{
                                    width: 18,
                                    height: 18,
                                    flex: "0 0 18px",
                                    marginTop: 1,
                                    borderRadius: 9,
                                    border: `1.5px solid ${C.ink}`,
                                    background: task.done ? C.ink : "transparent",
                                    color: C.chipActive,
                                    fontSize: 12,
                                    lineHeight: 1,
                                    display: "grid",
                                    placeItems: "center",
                                    cursor: "pointer"
                                  }}
                                  type="button"
                                >
                                  {task.done ? "✓" : ""}
                                </button>

                                <div style={{ minWidth: 0, flex: 1 }}>
                                  <div
                                    style={{
                                      fontSize: 12.5,
                                      fontWeight: 600,
                                      lineHeight: 1.2,
                                      whiteSpace: "nowrap",
                                      overflow: "hidden",
                                      textOverflow: "ellipsis",
                                      textDecoration: task.done ? "line-through" : "none",
                                      color: task.done ? C.inkMuted : C.ink
                                    }}
                                  >
                                    {task.title}
                                  </div>
                                  <div style={{ ...meta, fontSize: 12, marginTop: 1 }}>{task.meta}</div>
                                </div>

                                <div style={{ display: "flex", flexDirection: "column", flex: "0 0 16px" }}>
                                  <button
                                    aria-label={`Move ${task.title} up`}
                                    className="card-control"
                                    onClick={() => moveTask(task.id, -1)}
                                    style={{
                                      width: 18,
                                      height: 14,
                                      padding: 0,
                                      border: `1px solid ${C.ink}`,
                                      background: C.chip,
                                      color: C.ink,
                                      fontSize: 12,
                                      lineHeight: 1,
                                      cursor: "pointer"
                                    }}
                                    type="button"
                                  >
                                    ↑
                                  </button>
                                  <button
                                    aria-label={`Move ${task.title} down`}
                                    className="card-control"
                                    onClick={() => moveTask(task.id, 1)}
                                    style={{
                                      width: 18,
                                      height: 14,
                                      padding: 0,
                                      border: `1px solid ${C.ink}`,
                                      background: C.chip,
                                      color: C.ink,
                                      fontSize: 12,
                                      lineHeight: 1,
                                      cursor: "pointer"
                                    }}
                                    type="button"
                                  >
                                    ↓
                                  </button>
                                </div>
                              </div>
                            </div>
                          ))
                        )}
                      </div>

                      <div style={{ display: "flex", alignItems: "center", columnGap: 6 }}>
                        <span aria-hidden style={{ fontSize: 14, color: C.inkMuted }}>
                          +
                        </span>
                        <input
                          aria-label="Add a task"
                          className="card-control"
                          onChange={(event) => setDraft(event.target.value)}
                          onKeyDown={(event) => {
                            if (event.key === "Enter") {
                              event.preventDefault();
                              addDraft();
                            }
                          }}
                          placeholder="Add a task..."
                          style={{
                            flex: 1,
                            minWidth: 0,
                            border: "none",
                            borderBottom: `1.5px solid ${C.ink}`,
                            outline: "none",
                            background: "transparent",
                            fontFamily: FONT,
                            fontSize: 12,
                            color: C.ink,
                            padding: "3px 0"
                          }}
                          value={draft}
                        />
                      </div>
                      <div style={{ display: "flex", alignItems: "center", gap: 6 }}>
                        <button
                          aria-label="Dictate a task (demo)"
                          aria-pressed={listening}
                          className="card-control"
                          onClick={() => setListening((value) => !value)}
                          style={{
                            width: 26,
                            height: 26,
                            borderRadius: 13,
                            border: `1px solid ${C.ink}`,
                            background: listening ? C.chipActive : C.chip,
                            color: C.ink,
                            fontSize: 12,
                            cursor: "pointer"
                          }}
                          type="button"
                        >
                          {listening ? "●" : "🎙"}
                        </button>
                        <button
                          aria-label="Set a due date for the next task"
                          className="card-control"
                          onClick={() =>
                            setDueChip((chip) => (chip === "Due today" ? "Due tomorrow" : "Due today"))
                          }
                          style={{
                            padding: "4px 8px",
                            borderRadius: 8,
                            border: `1px solid ${C.ink}`,
                            background: dueChip ? C.chipActive : C.chip,
                            color: C.ink,
                            fontFamily: FONT,
                            fontSize: 12,
                            fontWeight: 600,
                            cursor: "pointer"
                          }}
                          type="button"
                        >
                          ↑↓ {dueChip ?? "Due date"}
                        </button>
                        {dueChip && (
                          <span style={{ ...meta, letterSpacing: 0 }}>{dueChip}</span>
                        )}
                      </div>
                    </div>

                    {/* Focus timer */}
                    <div style={cardStyle(C.lilac)}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>
                          ◷
                        </span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Focus session</span>
                        <span style={{ marginLeft: "auto", ...meta, fontSize: 12, letterSpacing: 0 }}>
                          {running ? "Running" : "Paused"}
                        </span>
                      </div>

                      <div
                        aria-live="polite"
                        style={{
                          fontSize: 12,
                          fontWeight: 600,
                          color: C.ink,
                          whiteSpace: "nowrap",
                          overflow: "hidden",
                          textOverflow: "ellipsis"
                        }}
                      >
                        {focusTitle}
                      </div>

                      <div style={{ flex: 1, display: "flex", flexDirection: "column", justifyContent: "center", minHeight: 0 }}>
                        <DotTimer text={mmss(seconds)} />
                        <div style={{ ...meta, marginTop: 6 }}>REMAINING</div>
                      </div>

                      <div style={{ display: "flex", alignItems: "center", columnGap: 6 }}>
                        <button
                          aria-label={running ? "Pause focus timer" : "Start focus timer"}
                          className="card-control"
                          onClick={toggleTimer}
                          style={{
                            flex: 1,
                            padding: "6px 9px",
                            borderRadius: 12,
                            border: `1.5px solid ${C.ink}`,
                            background: C.chipActive,
                            color: C.ink,
                            fontFamily: FONT,
                            fontSize: 12,
                            fontWeight: 600,
                            display: "flex",
                            alignItems: "center",
                            justifyContent: "center",
                            gap: 5,
                            cursor: "pointer"
                          }}
                          type="button"
                        >
                          <span aria-hidden style={{ fontSize: 12 }}>
                            {running ? "❚❚" : "▶"}
                          </span>
                          {running ? "Pause" : "Start"}
                        </button>
                        <button
                          aria-label="Reset the focus timer to 25 minutes"
                          className="card-control"
                          onClick={resetTimer}
                          style={{
                            width: 34,
                            height: 30,
                            borderRadius: 12,
                            border: `1.5px solid ${C.ink}`,
                            background: C.chip,
                            color: C.ink,
                            fontSize: 14,
                            cursor: "pointer"
                          }}
                          type="button"
                        >
                          ↻
                        </button>
                      </div>

                      <div style={{ display: "flex", alignItems: "center", gap: 5 }}>
                        <span style={{ ...meta, letterSpacing: 0 }}>◷ Set time</span>
                        {[-5, 5].map((amount) => (
                          <button
                            aria-label={`${amount > 0 ? "Add" : "Remove"} 5 minutes`}
                            className="card-control"
                            key={amount}
                            onClick={() => adjustTime(amount)}
                            style={{
                              flex: 1,
                              padding: "3px 0",
                              borderRadius: 7,
                              border: `1px solid ${C.ink}`,
                              background: C.chip,
                              color: C.ink,
                              fontFamily: FONT,
                              fontSize: 12,
                              fontWeight: 600,
                              cursor: "pointer"
                            }}
                            type="button"
                          >
                            {amount > 0 ? "+5" : "−5"}
                          </button>
                        ))}
                        <span style={{ ...meta, letterSpacing: 0 }}>{minutes} min</span>
                      </div>
                    </div>

                    {/* Notepad */}
                    <div style={cardStyle(C.butter)}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>
                          ✎
                        </span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Notepad</span>
                      </div>
                      <div style={{ ...meta, letterSpacing: 0 }}>Fri, Dec 4, 2026</div>
                      <textarea
                        aria-label="The scratch note"
                        className="card-control"
                        onChange={(event) => changeNote(event.target.value)}
                        onKeyDown={(event) => {
                          if ((event.ctrlKey || event.metaKey) && event.key === "Enter") {
                            event.preventDefault();
                            liftLine(event.currentTarget.selectionStart);
                          }
                        }}
                        placeholder="Write freely. Ctrl + Enter lifts the current line into Tasks."
                        style={{
                          flex: 1,
                          minHeight: 0,
                          width: "100%",
                          resize: "none",
                          border: `1.5px solid ${C.ink}`,
                          borderRadius: 6,
                          outline: "none",
                          background: "rgba(255,255,255,0.18)",
                          fontFamily: FONT,
                          fontSize: 12.5,
                          lineHeight: 1.45,
                          color: C.ink,
                          padding: 4
                        }}
                        value={note}
                      />
                      <div style={{ display: "flex", alignItems: "center", columnGap: 6 }}>
                        <span style={meta}>
                          {words} {words === 1 ? "WORD" : "WORDS"}
                        </span>
                        <span style={{ marginLeft: "auto", ...meta, letterSpacing: 0 }}>Ctrl + Enter</span>
                        <span aria-live="polite" style={{ ...meta, minWidth: 38, textAlign: "right", letterSpacing: 0 }}>
                          {saveState === "saving" ? "Saving…" : "Saved"}
                        </span>
                        <span aria-hidden style={{ color: C.inkMuted, fontSize: 12 }}>
                          🎙
                        </span>
                      </div>
                    </div>

                    {/* Events */}
                    <div style={cardStyle(C.sky)}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>
                          ≡
                        </span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Events</span>
                        <DayStepper label={dayLabel} onStep={(d) => setDayIndex((i) => Math.min(4, Math.max(0, i + d)))} />
                      </div>

                      <div style={{ display: "flex", justifyContent: "space-between", padding: "0 2px" }}>
                        {["M", "T", "W", "T", "F", "S", "S"].map((letter, i) => (
                          <span key={i} style={{ ...meta, letterSpacing: 0, width: 18, textAlign: "center" }}>
                            {letter}
                          </span>
                        ))}
                      </div>
                      <div style={{ display: "flex", justifyContent: "space-between", padding: "0 2px" }}>
                        {["30", "1", "2", "3", "4", "5", "6"].map((num) => (
                          <span
                            key={num}
                            style={{
                              width: 18,
                              height: 18,
                              borderRadius: 9,
                              display: "grid",
                              placeItems: "center",
                              background: num === "4" ? C.ink : "transparent",
                              color: num === "4" ? C.sky : C.inkMuted,
                              fontSize: 11,
                              fontWeight: 700
                            }}
                          >
                            {num}
                          </span>
                        ))}
                      </div>

                      {linked ? (
                        <div style={{ flex: 1, minHeight: 0, display: "flex", flexDirection: "column", gap: 4, overflow: "hidden" }}>
                          {AGENDA.map((event, index) => (
                            <div
                              key={event.title}
                              style={{
                                display: "flex",
                                alignItems: "center",
                                columnGap: 6,
                                padding: "5px 6px",
                                borderRadius: 8,
                                background: C.row
                              }}
                            >
                              <span style={{ ...meta, flex: "0 0 34px", letterSpacing: 0 }}>{event.range}</span>
                              <div style={{ minWidth: 0, flex: 1 }}>
                                <div
                                  style={{
                                    fontSize: 12.5,
                                    fontWeight: 600,
                                    lineHeight: 1.2,
                                    whiteSpace: "nowrap",
                                    overflow: "hidden",
                                    textOverflow: "ellipsis"
                                  }}
                                >
                                  {event.title}
                                </div>
                                <div style={{ ...meta, fontSize: 12, letterSpacing: 0 }}>{event.where}</div>
                              </div>
                              <button
                                aria-label={`${bells.includes(index) ? "Remove reminder for" : "Remind me about"} ${event.title}`}
                                aria-pressed={bells.includes(index)}
                                className="card-control"
                                onClick={() =>
                                  setBells((list) => (list.includes(index) ? list.filter((item) => item !== index) : [...list, index]))
                                }
                                style={{
                                  width: 22,
                                  height: 22,
                                  flex: "0 0 22px",
                                  borderRadius: 11,
                                  border: `1.5px solid ${C.ink}`,
                                  background: bells.includes(index) ? C.chipActive : "transparent",
                                  color: C.ink,
                                  fontSize: 12,
                                  lineHeight: 1,
                                  cursor: "pointer"
                                }}
                                type="button"
                              >
                                ♪
                              </button>
                            </div>
                          ))}
                        </div>
                      ) : (
                        <div style={{ flex: 1, minHeight: 0, display: "flex", flexDirection: "column", gap: 6 }}>
                          <p style={{ margin: 0, fontSize: 12.5, lineHeight: 1.45, color: C.ink }}>
                            No calendar linked. Link Google or Microsoft Calendar in Settings.
                          </p>
                          <button
                            className="card-control"
                            onClick={() => setLinked(true)}
                            style={{
                              alignSelf: "flex-start",
                              padding: "4px 10px",
                              borderRadius: 9,
                              border: `1px solid ${C.ink}`,
                              background: C.chip,
                              color: C.ink,
                              fontFamily: FONT,
                              fontSize: 12,
                              fontWeight: 600,
                              cursor: "pointer"
                            }}
                            type="button"
                          >
                            Link a calendar
                          </button>
                        </div>
                      )}

                      <div style={{ display: "flex", alignItems: "center", gap: 5 }}>
                        <span
                          aria-hidden
                          style={{
                            width: 7,
                            height: 7,
                            borderRadius: 4,
                            background: linked ? C.linked : C.inkFaint
                          }}
                        />
                        <span style={{ ...meta, letterSpacing: 0 }}>
                          {linked ? "Google Calendar · linked" : "No calendar linked"}
                        </span>
                      </div>
                    </div>
                  </div>
                )}

                {view === "Week" && (
                  <div style={{ flex: 1, minHeight: 0, display: "flex", flexDirection: "column", gap: GAP }}>
                    <div style={{ display: "flex", alignItems: "center", gap: 8 }}>
                      <span style={{ fontSize: 15, fontWeight: 700, color: C.shellText }}>Upcoming</span>
                      <span
                        style={{
                          padding: "3px 9px",
                          borderRadius: 9,
                          border: `1px solid ${C.shellMuted}`,
                          color: C.shellText,
                          fontSize: 12,
                          fontWeight: 600
                        }}
                      >
                        All
                      </span>
                      <span style={{ marginLeft: "auto", display: "flex", gap: 4 }}>
                        <button
                          aria-label="Previous week"
                          className="demo-shell-control"
                          onClick={() => setWeekOffset((v) => v - 1)}
                          style={{
                            width: 26,
                            height: 26,
                            borderRadius: 13,
                            border: `1px solid ${C.shellMuted}`,
                            background: "transparent",
                            color: C.shellMuted,
                            cursor: "pointer"
                          }}
                          type="button"
                        >
                          ‹
                        </button>
                        <button
                          aria-label="Next week"
                          className="demo-shell-control"
                          onClick={() => setWeekOffset((v) => v + 1)}
                          style={{
                            width: 26,
                            height: 26,
                            borderRadius: 13,
                            border: `1px solid ${C.shellMuted}`,
                            background: "transparent",
                            color: C.shellMuted,
                            cursor: "pointer"
                          }}
                          type="button"
                        >
                          ›
                        </button>
                      </span>
                    </div>
                    <div style={{ display: "flex", columnGap: GAP, flex: 1, minHeight: 0 }}>
                      {["Inbox", "Today", "Tomorrow", "Sunday"].map((col) => {
                        const isToday = col === "Today";
                        const style: CSSProperties = isToday
                          ? { ...cardStyle(C.mint), width: "auto", flex: 1 }
                          : { ...darkCard("1 1 0"), color: C.shellText };
                        return (
                          <div key={col} style={style}>
                            <span style={{ fontSize: 13, fontWeight: 700, color: isToday ? C.ink : C.shellText }}>
                              {col}
                              {col === "Today" && weekOffset !== 0 ? ` · ${weekOffset > 0 ? `+${weekOffset}` : weekOffset} wk` : ""}
                            </span>
                            <div style={{ display: "flex", flexDirection: "column", gap: 4, flex: 1, overflow: "hidden" }}>
                              {weekCols[col].map((item) => (
                                <div
                                  key={item}
                                  style={{
                                    padding: "5px 7px",
                                    borderRadius: 8,
                                    background: isToday ? C.row : "rgba(255,255,255,0.09)",
                                    fontSize: 12,
                                    fontWeight: 600,
                                    color: isToday ? C.ink : C.shellText,
                                    whiteSpace: "nowrap",
                                    overflow: "hidden",
                                    textOverflow: "ellipsis"
                                  }}
                                >
                                  {item}
                                </div>
                              ))}
                            </div>
                            <button
                              className={isToday ? "card-control" : "demo-shell-control"}
                              onClick={() =>
                                setWeekCols((cols) => ({
                                  ...cols,
                                  [col]: [...cols[col], `New task ${cols[col].length + 1}`]
                                }))
                              }
                              style={
                                isToday
                                  ? {
                                      padding: "4px 8px",
                                      borderRadius: 8,
                                      border: `1px solid ${C.ink}`,
                                      background: C.chip,
                                      color: C.ink,
                                      fontFamily: FONT,
                                      fontSize: 12,
                                      fontWeight: 600,
                                      cursor: "pointer"
                                    }
                                  : {
                                      padding: "4px 8px",
                                      borderRadius: 8,
                                      border: `1px solid ${C.shellMuted}`,
                                      background: "transparent",
                                      color: C.shellMuted,
                                      fontSize: 12,
                                      fontWeight: 600,
                                      cursor: "pointer"
                                    }
                              }
                              type="button"
                            >
                              + Add task
                            </button>
                          </div>
                        );
                      })}
                    </div>
                  </div>
                )}

                {view === "Insights" && (
                  <div style={{ display: "flex", columnGap: GAP, flex: 1, minHeight: 0 }}>
                    <div style={{ ...cardStyle(C.mint), width: "auto", flex: "0 0 340px" }}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>
                          ▦
                        </span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Your week starts here</span>
                      </div>
                      <div style={{ ...meta, letterSpacing: 0 }}>LAST 7 DAYS</div>
                      <div style={{ flex: 1, display: "flex", flexDirection: "column", justifyContent: "center" }}>
                        <div style={{ fontFamily: MONO, fontSize: 46, fontWeight: 700, lineHeight: 1 }}>{done + 18}</div>
                        <div style={{ fontSize: 13, fontWeight: 600, marginTop: 4 }}>Tasks completed</div>
                      </div>
                      <div style={{ display: "flex", flexDirection: "column", gap: 4 }}>
                        <div style={{ display: "flex", justifyContent: "space-between" }}>
                          <span style={meta}>◷ Focus time</span>
                          <span style={{ ...meta, letterSpacing: 0 }}>7h 25m</span>
                        </div>
                        <div style={{ display: "flex", justifyContent: "space-between" }}>
                          <span style={meta}>▦ Active days</span>
                          <span style={{ ...meta, letterSpacing: 0 }}>6 of 7</span>
                        </div>
                      </div>
                    </div>

                    <div style={{ ...cardStyle(C.lilac), width: "auto", flex: 1 }}>
                      <div style={{ display: "flex", alignItems: "center", gap: 6 }}>
                        <div style={{ display: "flex", gap: 2, background: C.trackDark, borderRadius: 9, padding: 2 }}>
                          {(["Tasks", "Focus"] as InsightMode[]).map((mode) => (
                            <button
                              aria-pressed={insight === mode}
                              className="card-control"
                              key={mode}
                              onClick={() => setInsight(mode)}
                              style={{
                                padding: "3px 10px",
                                borderRadius: 7,
                                border: "none",
                                background: insight === mode ? C.chipActive : "transparent",
                                color: C.ink,
                                fontFamily: FONT,
                                fontSize: 12,
                                fontWeight: 600,
                                cursor: "pointer"
                              }}
                              type="button"
                            >
                              {mode}
                            </button>
                          ))}
                        </div>
                        <span style={{ marginLeft: "auto", ...meta, letterSpacing: 0 }}>Nov 28 – Dec 4</span>
                      </div>
                      <div style={{ flex: 1, display: "flex", alignItems: "flex-end", gap: 8, minHeight: 0, padding: "0 4px" }}>
                        {insightData.map((value, index) => (
                          <div key={index} style={{ flex: 1, display: "flex", flexDirection: "column", alignItems: "center", gap: 4 }}>
                            <div style={{ width: "100%", height: 110, display: "flex", alignItems: "flex-end" }} aria-hidden>
                              <div style={{ width: "100%", height: `${(value / insightMax) * 100}%`, background: C.ink, borderRadius: "4px 4px 0 0" }} />
                            </div>
                            <span style={{ ...meta, fontSize: 12, letterSpacing: 0 }}>{WEEK_DAYS[index]}</span>
                            <span style={{ ...meta, fontSize: 12, letterSpacing: 0 }}>{WEEK_DATES[index]}</span>
                          </div>
                        ))}
                      </div>
                      <div style={meta}>
                        {insight === "Tasks" ? "TASKS PER DAY · LAST 7 DAYS" : "FOCUSED MINUTES PER DAY · LAST 7 DAYS"}
                      </div>
                    </div>
                  </div>
                )}

                {view === "Clips" && (
                  <div style={{ flex: 1, minHeight: 0, display: "flex", flexDirection: "column", gap: GAP }}>
                    <div style={{ display: "flex", alignItems: "center", gap: 8 }}>
                      <span style={{ fontSize: 15, fontWeight: 700, color: C.shellText }}>Clips</span>
                      <span style={{ ...meta, color: C.shellMuted, letterSpacing: 0 }}>RECENT CLIPBOARD</span>
                    </div>
                    <div style={{ display: "flex", columnGap: GAP, flex: 1, minHeight: 0 }}>
                      {CLIPS.map((clip) => (
                        <div key={clip.title} style={darkCard("1 1 0")}>
                          <span style={{ ...meta, color: C.shellMuted, letterSpacing: 0 }}>{clip.kind.toUpperCase()}</span>
                          <span style={{ fontSize: 12.5, fontWeight: 700, lineHeight: 1.3 }}>{clip.title}</span>
                          <span style={{ fontSize: 12, color: C.shellMuted, lineHeight: 1.4, flex: 1, overflow: "hidden" }}>
                            {clip.body}
                          </span>
                          <button
                            className="demo-shell-control"
                            onClick={() => copyClip(clip.title, clip.body)}
                            style={{
                              padding: "4px 8px",
                              borderRadius: 8,
                              border: `1px solid ${C.shellMuted}`,
                              background: copied === clip.title ? C.active : "transparent",
                              color: C.shellText,
                              fontSize: 12,
                              fontWeight: 600,
                              cursor: "pointer"
                            }}
                            type="button"
                          >
                            {copied === clip.title ? "Copied ✓" : "Copy Text"}
                          </button>
                        </div>
                      ))}
                    </div>
                    <p style={{ margin: 0, fontSize: 12, color: C.shellMuted, textAlign: "center" }}>
                      Copy something and it lands here. Click a clip to paste it back — demo only, nothing leaves this page.
                    </p>
                  </div>
                )}

                {view === "EndOfDay" && (
                  <div style={{ flex: 1, minHeight: 0, display: "flex", flexDirection: "column", gap: GAP }}>
                    <div style={{ display: "flex", alignItems: "center", gap: 8 }}>
                      <span style={{ fontSize: 15, fontWeight: 700, color: C.shellText }}>End of day</span>
                      <span
                        style={{
                          padding: "3px 9px",
                          borderRadius: 9,
                          border: `1px solid ${C.shellMuted}`,
                          color: C.shellText,
                          fontSize: 12,
                          fontWeight: 600
                        }}
                      >
                        Wrap up
                      </span>
                      <span style={{ marginLeft: "auto", ...meta, color: C.shellMuted, letterSpacing: 0 }}>FRI, DEC 4</span>
                    </div>
                    <div style={{ display: "flex", columnGap: GAP, flex: 1, minHeight: 0 }}>
                      <div style={darkCard("0 0 380px")}>
                        <span style={{ fontSize: 13, fontWeight: 700 }}>Carry-over</span>
                        <div style={{ display: "flex", flexDirection: "column", gap: 4, flex: 1, overflow: "hidden" }}>
                          <span style={{ ...meta, color: C.shellMuted, letterSpacing: 0 }}>COMPLETED TODAY · {done}</span>
                          {tasks
                            .filter((task) => task.done)
                            .map((task) => (
                              <span key={task.id} style={{ fontSize: 12, textDecoration: "line-through", color: C.shellMuted }}>
                                ✓ {task.title}
                              </span>
                            ))}
                          <span style={{ ...meta, color: C.shellMuted, letterSpacing: 0, marginTop: 4 }}>
                            STILL OPEN · {open.length}
                          </span>
                          {open.map((task) => (
                            <span key={task.id} style={{ fontSize: 12 }}>
                              ○ {task.title}
                            </span>
                          ))}
                        </div>
                        <button
                          className="demo-shell-control"
                          onClick={carryOpen}
                          style={{
                            padding: "5px 8px",
                            borderRadius: 8,
                            border: `1px solid ${C.shellMuted}`,
                            background: "transparent",
                            color: C.shellText,
                            fontSize: 12,
                            fontWeight: 600,
                            cursor: "pointer"
                          }}
                          type="button"
                        >
                          Carry {open.length} open to tomorrow{carried > 0 ? ` (${carried} carried)` : ""}
                        </button>
                      </div>

                      <div style={darkCard("1 1 0")}>
                        <span style={{ fontSize: 13, fontWeight: 700 }}>One line about today</span>
                        <div style={{ display: "flex", gap: 6 }}>
                          <input
                            aria-label="Journal line"
                            className="demo-shell-control"
                            onChange={(event) => setJournal(event.target.value)}
                            onKeyDown={(event) => {
                              if (event.key === "Enter") {
                                event.preventDefault();
                                addJournal();
                              }
                            }}
                            placeholder="Journal line..."
                            style={{
                              flex: 1,
                              minWidth: 0,
                              border: `1px solid ${C.shellMuted}`,
                              borderRadius: 8,
                              outline: "none",
                              background: "transparent",
                              color: C.shellText,
                              fontSize: 12,
                              padding: "5px 8px"
                            }}
                            value={journal}
                          />
                          <button
                            className="demo-shell-control"
                            onClick={addJournal}
                            style={{
                              padding: "5px 10px",
                              borderRadius: 8,
                              border: `1px solid ${C.shellMuted}`,
                              background: C.active,
                              color: C.shellText,
                              fontSize: 12,
                              fontWeight: 600,
                              cursor: "pointer"
                            }}
                            type="button"
                          >
                            Add
                          </button>
                        </div>
                        <div style={{ display: "flex", flexDirection: "column", gap: 3, overflow: "hidden" }}>
                          {journalLines.map((line, i) => (
                            <span key={i} style={{ fontSize: 12, color: C.shellMuted }}>
                              “{line}”
                            </span>
                          ))}
                        </div>
                        <span style={{ ...meta, color: C.shellMuted, letterSpacing: 0, marginTop: "auto" }}>
                          TOMORROW · BLOCKS
                        </span>
                        <div style={{ display: "flex", gap: 4 }}>
                          {HOURS.map((hour, i) => (
                            <span
                              key={hour}
                              style={{
                                flex: 1,
                                textAlign: "center",
                                padding: "4px 0",
                                borderRadius: 7,
                                border: `1px solid ${i === 2 ? C.shellText : C.shellMuted}`,
                                background: i === 2 ? C.active : "transparent",
                                fontSize: 11,
                                fontWeight: 600
                              }}
                            >
                              {hour}
                            </span>
                          ))}
                        </div>
                      </div>
                    </div>
                  </div>
                )}

                {view === "Settings" && (
                  <div
                    style={{
                      flex: 1,
                      minHeight: 0,
                      borderRadius: 16,
                      padding: "10px 12px",
                      background: "rgba(255,255,255,0.045)",
                      color: C.shellText
                    }}
                  >
                    <div style={{ display: "flex", alignItems: "baseline", gap: 8 }}>
                      <span style={{ fontSize: 15, fontWeight: 700 }}>Settings</span>
                      <span style={{ fontSize: 12, color: C.shellMuted }}>1.0.0 · local-first</span>
                      <span style={{ marginLeft: "auto", fontSize: 12, color: C.shellMuted }}>READ-ONLY DEMO</span>
                    </div>

                    <div
                      style={{
                        display: "grid",
                        gridTemplateColumns: "1fr 1fr",
                        gap: 6,
                        marginTop: 8
                      }}
                    >
                      <SettingRow label="Open chord" value="Alt + N" />
                      <SettingRow label="Calendar" value={linked ? "Google · linked" : "Not linked"} />
                      <SettingRow label="Appearance" value="Liquid glass · Glass" />
                      <SettingRow label="Card surface" value="Solid paper" />
                      <SettingRow label="Updates" value="Manual" />
                      <SettingRow label="Data" value="SQLCipher · local" />
                    </div>

                    <p style={{ margin: "8px 0 0", fontSize: 12, lineHeight: 1.4, color: C.shellMuted }}>
                      The four cards stay on the pastel palette in this demo. Use the tabs to try the views.
                    </p>
                  </div>
                )}
              </div>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
