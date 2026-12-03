"use client";

/**
 * One showcase slot for a real capture of the shipped app.
 *
 * The frame reserves the capture's exact aspect ratio from the width and height it is given, so a
 * slow image never shifts the page and a retina file stays sharp. Until the PNG exists in
 * public/screenshots the slot falls back to a quiet card that names the file still to be dropped in
 * - never a broken-image icon, never a dashed gap. The fallback is armed from the image's error
 * event and from a mount check, because a 404 that lands before hydration never fires onError.
 */

import Image from "next/image";
import { useEffect, useRef, useState } from "react";

type ShotProps = {
 src: string;
 alt: string;
 width: number;
 height: number;
 /** Short name for the capture, used only by the fallback card. */
 label: string;
 caption?: string;
 tone?: "light" | "dark";
 priority?: boolean;
 className?: string;
 /** Whether the capture sits on the paper sticker frame. App captures use the wallpaper itself. */
 framed?: boolean;
};

export default function Shot({
 src,
 alt,
 width,
 height,
 label,
 caption,
 tone = "light",
 priority = false,
 className = "",
 framed = true
}: ShotProps) {
 const [missing, setMissing] = useState(false);
 const imgRef = useRef<HTMLImageElement | null>(null);
 const dark = tone === "dark";

 // A capture that 404s before React hydrates still reports complete with no pixels and never fires
 // onError, and a capture below the fold does not load until it is scrolled to. Both cases are
 // covered the same way: look at the node on a short interval until it either has pixels or has
 // finished loading with none.
 useEffect(() => {
 const node = imgRef.current;
 if (!node) return;
 let ticks = 0;
 const check = () => {
 ticks += 1;
 if (node.complete && node.naturalWidth === 0) setMissing(true);
 // Stop looking after a few seconds: an image that has not loaded by then is not coming.
 if (ticks > 20) stop();
 };
 const stop = () => {
 window.clearInterval(timer);
 node.removeEventListener("load", check);
 node.removeEventListener("error", check);
 };
 node.addEventListener("load", check);
 node.addEventListener("error", check);
 const timer = window.setInterval(check, 400);
 return stop;
 }, [src]);

 return (
 <figure className={"m-0 " + className}>
 <div className={(framed ? "sticker-card overflow-hidden " + (dark ? "bg-ink" : "bg-paperDeep") : "overflow-hidden")}>
 {missing ? (
 <div
 className={
 "flex w-full flex-col items-center justify-center gap-2 px-6 py-10 text-center " +
 (dark ? "text-paper/70" : "text-muted")
 }
 style={{ aspectRatio: width + " / " + height }}
 >
 <span className="font-mono text-[10.5px] uppercase tracking-[0.18em]">{label}</span>
 <span
 className={
 "font-display text-[clamp(1.1rem,3vw,1.5rem)] uppercase leading-none " +
 (dark ? "text-paper" : "text-ink")
 }
 >
 Capture on its way
 </span>
 <code className="max-w-full break-all font-mono text-[10.5px]">{src}</code>
 </div>
 ) : (
 <Image
 alt={alt}
 className="h-auto w-full"
 height={height}
 onError={() => setMissing(true)}
 priority={priority}
 ref={imgRef}
 src={src}
 width={width}
 />
 )}
 </div>
 {caption ? (
 <figcaption className="mt-3 text-[11px] font-bold uppercase leading-relaxed tracking-[0.14em] text-muted">
 {caption}
 </figcaption>
 ) : null}
 </figure>
 );
}
