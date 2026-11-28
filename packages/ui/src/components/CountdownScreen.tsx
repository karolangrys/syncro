import * as React from "react";
import { Spinner } from "./ui/spinner.js";
import { Progress } from "./ui/progress.js";

export type CountdownMode = "loading" | "countdown";

export interface CountdownScreenProps {
  mode?: CountdownMode;
  title?: string;
  description?: string;
  seconds?: number;
  totalSeconds?: number;
  onComplete?: () => void;
}

export function CountdownScreen({
  mode = "loading",
  title,
  description,
  seconds = 3,
  totalSeconds,
  onComplete,
}: CountdownScreenProps) {
  const initialTotalRef = React.useRef(Math.max(1, totalSeconds ?? seconds));
  const completedRef = React.useRef(false);

  React.useEffect(() => {
    if (totalSeconds && totalSeconds > 0) {
      initialTotalRef.current = totalSeconds;
    } else if (seconds > initialTotalRef.current) {
      initialTotalRef.current = seconds;
    }
  }, [seconds, totalSeconds]);

  React.useEffect(() => {
    if (mode !== "countdown") return;
    if (seconds <= 0 && !completedRef.current) {
      completedRef.current = true;
      onComplete?.();
    } else if (seconds > 0) {
      completedRef.current = false;
    }
  }, [mode, seconds, onComplete]);

  const safeSeconds = Math.max(0, Math.ceil(seconds));
  const denom = Math.max(1, initialTotalRef.current);
  const progress =
    mode === "countdown"
      ? Math.min(100, Math.max(0, ((denom - safeSeconds) / denom) * 100))
      : 0;

  return (
    <div className="flex flex-col items-center justify-center min-h-[300px] gap-6 p-8">
      {mode === "loading" ? (
        <>
          <Spinner className="h-12 w-12" />
          {title && <h2 className="text-2xl font-bold text-center">{title}</h2>}
          {description && (
            <p className="text-muted-foreground text-center">{description}</p>
          )}
        </>
      ) : (
        <>
          {title && <h2 className="text-2xl font-bold text-center">{title}</h2>}
          <div className="text-8xl font-bold tabular-nums">{safeSeconds}</div>
          {description && (
            <p className="text-muted-foreground text-center">{description}</p>
          )}
          <div className="w-full max-w-xs">
            <Progress value={progress} />
          </div>
        </>
      )}
    </div>
  );
}
