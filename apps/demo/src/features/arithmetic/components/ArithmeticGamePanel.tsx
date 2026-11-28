import { useState, useRef, useEffect } from "react";
import {
  Button,
  Card,
  CardContent,
  CardHeader,
  CardTitle,
  Input,
} from "@syncro/ui";
import { useSyncroGame } from "@syncro/react";
import { arithmeticGame } from "../../../registry";

function computeExpectedAnswer(
  a: number,
  operator: string,
  b: number,
): number | null {
  switch (operator) {
    case "+":
      return a + b;
    case "-":
      return a - b;
    case "*":
      return a * b;
    case "/":
      return b !== 0 ? Math.trunc(a / b) : null;
    default:
      return null;
  }
}

export interface ArithmeticGamePanelProps {
  displaySeconds?: number;
  isHost?: boolean;
  onAbort?: () => void;
}

export function ArithmeticGamePanel({
  displaySeconds,
  isHost,
  onAbort,
}: ArithmeticGamePanelProps) {
  const { privateState, sendAction, lastError } = useSyncroGame(arithmeticGame);
  const [inputValue, setInputValue] = useState("");
  const inputRef = useRef<HTMLInputElement>(null);
  const submittedProblemRef = useRef<string | null>(null);

  const correctAnswers =
    privateState && privateState.phase !== "waiting"
      ? privateState.correctAnswers
      : 0;

  // Clear and refocus whenever correctAnswers advances
  const prevCorrectRef = useRef(correctAnswers);
  useEffect(() => {
    if (correctAnswers > prevCorrectRef.current) {
      prevCorrectRef.current = correctAnswers;
      submittedProblemRef.current = null;
      setInputValue("");
      inputRef.current?.focus();
    }
  }, [correctAnswers]);

  useEffect(() => {
    inputRef.current?.focus();
  }, []);

  if (
    !privateState ||
    privateState.phase === "waiting" ||
    privateState.operandA == null ||
    privateState.operandB == null ||
    !privateState.operator
  ) {
    return (
      <Card className="max-w-md mx-auto mt-8">
        <CardContent className="py-8 text-center text-muted-foreground">
          Loading game state…
        </CardContent>
      </Card>
    );
  }

  const { operandA, operator, operandB, secondsRemaining } = privateState;
  const shownSeconds = displaySeconds ?? secondsRemaining;
  const problemKey = `${correctAnswers}:${operandA}${operator}${operandB}`;

  const submitAnswer = (raw: string) => {
    const trimmed = raw.trim();
    if (!trimmed) return;
    const num = Number(trimmed);
    if (!Number.isInteger(num)) return;
    submittedProblemRef.current = problemKey;
    void sendAction("ANSWER", String(num));
  };

  const handleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const val = e.target.value;
    setInputValue(val);

    const trimmed = val.trim();
    if (!trimmed || submittedProblemRef.current === problemKey) return;

    const num = Number(trimmed);
    if (!Number.isInteger(num)) return;

    // Auto-submit instantly ONLY when the typed integer matches the expected answer,
    // avoiding per-keystroke wrong-digit spam and rate-limit exhaustion!
    const expected = computeExpectedAnswer(operandA, operator, operandB);
    if (expected !== null && num === expected) {
      submitAnswer(trimmed);
    }
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    submitAnswer(inputValue);
  };

  return (
    <Card className="max-w-md mx-auto mt-8">
      <CardHeader>
        <div className="flex items-center justify-between">
          <CardTitle>Arithmetic Race</CardTitle>
          <span className="text-sm font-medium tabular-nums text-muted-foreground">
            {shownSeconds}s
          </span>
        </div>
      </CardHeader>
      <CardContent className="flex flex-col gap-6">
        <div className="text-5xl font-bold text-center py-4 tracking-wide">
          {operandA} {operator} {operandB} = ?
        </div>

        <form onSubmit={handleSubmit} className="flex flex-col gap-3">
          <Input
            ref={inputRef}
            type="number"
            value={inputValue}
            onChange={handleChange}
            placeholder="Type answer (or press Enter)…"
            className="text-center text-xl h-14"
            autoComplete="off"
          />
          {lastError && (
            <p className="text-center text-xs text-destructive">{lastError}</p>
          )}
        </form>

        <div className="flex items-center justify-between text-sm text-muted-foreground">
          <span>
            Correct answers:{" "}
            <strong className="text-foreground">{correctAnswers}</strong>
          </span>
          {isHost && onAbort && (
            <Button variant="outline" size="sm" onClick={onAbort}>
              Abort Game
            </Button>
          )}
        </div>
      </CardContent>
    </Card>
  );
}
