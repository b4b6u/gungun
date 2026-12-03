"use client";

/**
 * Fig. 01 — a playable model of the current Gungun workspace.
 *
 * The workspace is drawn at its native 1000 × 340 px and scaled as one piece, so the
 * four-card proportions stay true at every width. The cards deliberately keep the
 * pastel palette from the shipped default; there is no theme picker in this demo.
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
  mint: "#8DBA98",
  lilac: "#A39CD0",
  butter: "#D2CA72",
  sky: "#8CB1CD",
  ink: "#17251E",
  inkMuted: "#24352B",
  inkFaint: "rgba(23,37,30,0.28)",
  row: "rgba(255,255,255,0.62)",
  chip: "rgba(255,255,255,0.55)",
  chipActive: "#F4E9D0",
  trackDark: "rgba(23,37,30,0.18)",
  linked: "#1F4D37"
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
type Tab = "Workspace" | "Insights" | "Settings";
type TaskFilter = "open" | "done";

const SEED: Task[] = [
  { id: 1, title: "Send the deck to Priya", done: false, meta: "Added Mon 10 Nov" },
  { id: 2, title: "Book the studio for Thursday", done: false, meta: "Added Tue 11 Nov" },
  { id: 3, title: "Clear the inbox", done: true, meta: "Completed" },
  { id: 4, title: "Pick a title for the launch note", done: false, meta: "Due Fri 14 Nov · 17:00" }
];

const AGENDA = [
  { range: "09:30", title: "Stand-up", where: "Meet · 15 min" },
  { range: "11:00", title: "Design review", where: "Studio · 45 min" },
  { range: "14:30", title: "Ship the release", where: "Deep work · 90 min" }
];

const mmss = (total: number) =>
  `${Math.floor(total / 60).toString().padStart(2, "0")}:${(total % 60).toString().padStart(2, "0")}`;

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

export default function AppDemo() {
  const wrapRef = useRef<HTMLDivElement>(null);
  const saveTimer = useRef<number | null>(null);
  const nextId = useRef(100);
  const [scale, setScale] = useState(1);

  const [tab, setTab] = useState<Tab>("Workspace");
  const [collapsed, setCollapsed] = useState(false);
  const [tasks, setTasks] = useState<Task[]>(SEED);
  const [filter, setFilter] = useState<TaskFilter>("open");
  const [draft, setDraft] = useState("");
  const [note, setNote] = useState(
    "Three things today, not thirty.\n\nThe deck first — everything else is a flower worth sniffing later."
  );
  const [saveState, setSaveState] = useState<"saved" | "saving">("saved");
  const [minutes, setMinutes] = useState(DEFAULT_MINUTES);
  const [seconds, setSeconds] = useState(DEFAULT_MINUTES * 60);
  const [running, setRunning] = useState(false);
  const [bells, setBells] = useState<number[]>([]);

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
  const visible = filter === "open" ? open : tasks.filter((task) => task.done);
  const focusTitle = open[0]?.title ?? "Focus session";
  const words = useMemo(() => note.trim().split(/\s+/).filter(Boolean).length, [note]);
  const today = useMemo(
    () => new Date().toLocaleDateString("en-GB", { weekday: "short", day: "numeric", month: "short", year: "numeric" }),
    []
  );
  const todayShort = useMemo(
    () => new Date().toLocaleDateString("en-GB", { weekday: "short", day: "numeric", month: "short" }).toUpperCase(),
    []
  );

  const addTask = (title: string, noteMeta = "Added just now") => {
    const clean = title.trim();
    if (!clean) return;
    setTasks((list) => [{ id: nextId.current++, title: clean, done: false, meta: noteMeta }, ...list]);
    setFilter("open");
  };

  const addDraft = () => {
    addTask(draft);
    setDraft("");
  };

  const toggle = (id: number) =>
    setTasks((list) =>
      list.map((task) => (task.id === id ? { ...task, done: !task.done, meta: task.done ? "Added today" : "Completed" } : task))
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

  const extend = (amount: number) => {
    setMinutes((value) => value + amount);
    setSeconds((value) => value + amount * 60);
    setRunning(true);
  };

  const progress = Math.min(1, Math.max(0, 1 - seconds / (minutes * 60)));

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
                    {(["Workspace", "Insights", "Settings"] as Tab[]).map((name) => (
                      <button
                        aria-selected={tab === name}
                        key={name}
                        onClick={() => setTab(name)}
                        role="tab"
                        style={{
                          padding: "4px 9px",
                          borderRadius: 9,
                          border: `1px solid ${tab === name ? C.shellMuted : "#6F6A61"}`,
                          background: tab === name ? C.active : "transparent",
                          color: tab === name ? C.shellText : C.shellMuted,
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

                {tab === "Workspace" && (
                  <div style={{ display: "flex", columnGap: GAP, flex: 1, minHeight: 0 }}>
                    {/* Tasks */}
                    <div style={cardStyle(C.mint)}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>▣</span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Today&rsquo;s tasks</span>
                      </div>

                      <div style={{ display: "flex", alignItems: "center", gap: 5 }}>
                        <button
                          aria-pressed={filter === "open"}
                          className="card-control"
                          onClick={() => setFilter("open")}
                          style={{
                            padding: "3px 8px",
                            borderRadius: 8,
                            border: `1px solid ${C.ink}`,
                            background: filter === "open" ? C.chipActive : C.chip,
                            color: C.ink,
                            fontFamily: FONT,
                            fontSize: 12,
                            fontWeight: 600,
                            cursor: "pointer"
                          }}
                          type="button"
                        >
                          To do {open.length}
                        </button>
                        <button
                          aria-pressed={filter === "done"}
                          className="card-control"
                          onClick={() => setFilter("done")}
                          style={{
                            padding: "3px 8px",
                            borderRadius: 8,
                            border: `1px solid ${C.ink}`,
                            background: filter === "done" ? C.chipActive : C.chip,
                            color: C.ink,
                            fontFamily: FONT,
                            fontSize: 12,
                            fontWeight: 600,
                            cursor: "pointer"
                          }}
                          type="button"
                        >
                          Completed {done}
                        </button>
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
                          <div style={{ ...meta, paddingTop: 8 }}>{filter === "open" ? "Nothing left here." : "Nothing completed yet."}</div>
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
                        <span aria-hidden style={{ fontSize: 14, color: C.inkMuted }}>+</span>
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
                          placeholder="Add a task, press Enter"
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
                    </div>

                    {/* Focus timer */}
                    <div style={cardStyle(C.lilac)}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>◷</span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Focus timer</span>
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
                        <div style={{ fontFamily: MONO, fontSize: 46, fontWeight: 700, letterSpacing: "0.03em", lineHeight: 1 }}>
                          {mmss(seconds)}
                        </div>
                        <div style={{ ...meta, marginTop: 3 }}>REMAINING · {minutes} MIN</div>
                        <div
                          aria-hidden
                          style={{
                            height: 4,
                            borderRadius: 2,
                            marginTop: 7,
                            background: C.trackDark,
                            overflow: "hidden"
                          }}
                        >
                          <div
                            style={{
                              height: "100%",
                              width: `${Math.min(100, Math.max(0, progress * 100))}%`,
                              background: C.ink
                            }}
                          />
                        </div>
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
                          <span aria-hidden style={{ fontSize: 12 }}>{running ? "❚❚" : "▶"}</span>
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
                        <span style={{ ...meta, letterSpacing: 0 }}>Extend</span>
                        {[5, 10, 15].map((amount) => (
                          <button
                            aria-label={`Add ${amount} minutes`}
                            className="card-control"
                            key={amount}
                            onClick={() => extend(amount)}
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
                            +{amount}
                          </button>
                        ))}
                      </div>
                    </div>

                    {/* Notepad */}
                    <div style={cardStyle(C.butter)}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>✎</span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Notepad</span>
                      </div>
                      <div style={{ ...meta, letterSpacing: 0 }}>{today}</div>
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
                        <span style={meta}>{words} {words === 1 ? "WORD" : "WORDS"}</span>
                        <span style={{ marginLeft: "auto", ...meta, letterSpacing: 0 }}>Ctrl + Enter</span>
                        <span aria-live="polite" style={{ ...meta, minWidth: 38, textAlign: "right", letterSpacing: 0 }}>
                          {saveState === "saving" ? "Saving…" : "Saved"}
                        </span>
                      </div>
                    </div>

                    {/* Events */}
                    <div style={cardStyle(C.sky)}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>▤</span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Events</span>
                        <span style={{ marginLeft: "auto", ...meta, letterSpacing: 0 }}>TODAY</span>
                      </div>
                      <div style={{ ...meta, letterSpacing: 0 }}>{todayShort}</div>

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

                      <div style={{ display: "flex", alignItems: "center", gap: 5 }}>
                        <span aria-hidden style={{ width: 7, height: 7, borderRadius: 4, background: C.linked }} />
                        <span style={{ ...meta, letterSpacing: 0 }}>Google Calendar · linked</span>
                      </div>
                    </div>
                  </div>
                )}

                {tab === "Insights" && (
                  <div style={{ display: "flex", columnGap: GAP, flex: 1, minHeight: 0 }}>
                    <div style={{ ...cardStyle(C.mint), width: "auto", flex: "0 0 385px" }}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>▦</span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Momentum</span>
                      </div>
                      <div style={{ ...meta, letterSpacing: 0 }}>LAST 7 DAYS</div>
                      <div style={{ flex: 1, display: "flex", flexDirection: "column", justifyContent: "center" }}>
                        <div style={{ fontFamily: MONO, fontSize: 46, fontWeight: 700, lineHeight: 1 }}>{done + 18}</div>
                        <div style={{ fontSize: 13, fontWeight: 600, marginTop: 4 }}>tasks completed</div>
                        <div style={{ ...meta, marginTop: 8 }}>6 AHEAD OF THE WEEK BEFORE</div>
                      </div>
                      <div style={meta}>7 H FOCUSED · 4 ACTIVE DAYS</div>
                    </div>

                    <div style={{ ...cardStyle(C.lilac), width: "auto", flex: 1 }}>
                      <div style={{ display: "flex", alignItems: "center", gap: 7 }}>
                        <span aria-hidden style={{ fontSize: 12, color: C.inkMuted }}>▥</span>
                        <span style={{ fontSize: 14, fontWeight: 600 }}>Focus, by day</span>
                      </div>
                      <div style={{ ...meta, letterSpacing: 0 }}>{todayShort} — 7 DAYS</div>
                      <div style={{ flex: 1, display: "flex", alignItems: "flex-end", gap: 6, minHeight: 0 }}>
                        {[3, 5, 2, 6, 4, 7, 3].map((value, index) => (
                          <div key={index} style={{ flex: 1, display: "flex", flexDirection: "column", alignItems: "center", gap: 3 }}>
                            <div style={{ width: "100%", height: 96, display: "flex", alignItems: "flex-end" }} aria-hidden>
                              <div style={{ position: "relative", width: "100%", height: `${(value / 7) * 100}%` }}>
                                <div style={{ position: "absolute", inset: 0, background: "rgba(23,37,30,0.16)" }} />
                                <div style={{ position: "absolute", inset: 0, background: C.ink }} />
                              </div>
                            </div>
                            <span style={{ ...meta, fontSize: 12, letterSpacing: 0 }}>{["M", "T", "W", "T", "F", "S", "S"][index]}</span>
                          </div>
                        ))}
                      </div>
                      <div style={{ display: "flex", gap: 10 }}>
                        <span style={meta}>■ COMPLETED</span>
                        <span style={{ ...meta, color: C.inkMuted }}>■ PLANNED</span>
                      </div>
                    </div>
                  </div>
                )}

                {tab === "Settings" && (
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
                      <span style={{ fontSize: 12, color: C.shellMuted }}>1.1.0 · local-first</span>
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
                      <SettingRow label="Calendar" value="Google · linked" />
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
