"use client";

/**
 * A one-line command with its own copy button.
 *
 * Clipboard access fails on http, in some embedded browsers and whenever a permission is denied,
 * so a failed copy selects the text instead and says so in the button - the reader always has a
 * second way to get the line.
 */

import { useRef, useState } from "react";

export default function CopyCommand({
  command,
  label = "Copy"
}: {
  command: string;
  label?: string;
}) {
  const codeRef = useRef<HTMLElement>(null);
  const [state, setState] = useState<"idle" | "copied" | "manual">("idle");

  async function onCopy() {
    try {
      await navigator.clipboard.writeText(command);
      setState("copied");
    } catch {
      const node = codeRef.current;
      if (node) {
        const range = document.createRange();
        range.selectNodeContents(node);
        const selection = window.getSelection();
        selection?.removeAllRanges();
        selection?.addRange(range);
      }
      setState("manual");
    }
    window.setTimeout(() => setState("idle"), 2600);
  }

  return (
    <div className="mt-4 flex min-w-0 flex-col gap-2 sm:flex-row sm:items-stretch">
      <code
        ref={codeRef}
        className="min-w-0 flex-1 overflow-x-auto whitespace-pre rounded-lg border-2 border-paper/60 bg-[#082019] px-3 py-2.5 font-mono text-[12px] leading-relaxed text-paperSolid"
      >
        {command}
      </code>
      <button
        className="shrink-0 touch-manipulation rounded-lg border-2 border-ink bg-paper px-4 py-2.5 text-[11px] font-bold uppercase tracking-[0.14em] text-ink transition-colors hover:bg-paperDeep"
        onClick={onCopy}
        type="button"
      >
        <span aria-live="polite">
          {state === "copied" ? "Copied" : state === "manual" ? "Press Ctrl + C" : label}
        </span>
      </button>
    </div>
  );
}
