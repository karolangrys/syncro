import { useState, useEffect, useRef } from "react";
import { useNavigate } from "@tanstack/react-router";
import { useSyncroGame } from "@syncro/react";
import {
  ConnectionStatusBadge,
  GameDebugPanel,
  LobbyView,
  CountdownScreen,
  EndScreenLayout,
  LeaderboardTable,
  Button,
  Card,
  CardContent,
  CardHeader,
  CardTitle,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
  Input,
  Label,
} from "@syncro/ui";
import { ArithmeticGamePanel } from "../../features/arithmetic/components/ArithmeticGamePanel";
import { arithmeticGame } from "../../registry";

const AVAILABLE_GAMES = [{ id: "arithmetic", label: "Arithmetic Race" }];

type Difficulty = "easy" | "medium" | "hard";

export function LobbyPage() {
  const navigate = useNavigate();
  const {
    lobbyId,
    playerId,
    players,
    inviteCode,
    activeGame,
    publicState,
    privateState,
    lastFinishedPublicState,
    lastError,
    startGame,
    abortGame,
    leaveLobby,
    toggleReady,
    kickPlayer,
    transferOwnership,
    clearFinishedResult,
    clearError,
  } = useSyncroGame(arithmeticGame);

  const [selectedGameId, setSelectedGameId] = useState("arithmetic");
  const [difficulty, setDifficulty] = useState<Difficulty>("easy");
  const [durationSeconds, setDurationSeconds] = useState(60);
  const [clientTime, setClientTime] = useState<number | null>(null);

  useEffect(() => {
    if (!lobbyId) {
      navigate({ to: "/" });
    }
  }, [lobbyId, navigate]);

  // Smooth client-side countdown synced whenever a fresh server publicState arrives
  const syncAnchorRef = useRef<{ seconds: number; syncedAtMs: number } | null>(
    null,
  );

  useEffect(() => {
    if (!publicState || !activeGame) {
      syncAnchorRef.current = null;
      setClientTime(null);
      return;
    }

    syncAnchorRef.current = {
      seconds: publicState.secondsRemaining,
      syncedAtMs: Date.now(),
    };
    setClientTime(publicState.secondsRemaining);

    const interval = setInterval(() => {
      const anchor = syncAnchorRef.current;
      if (!anchor) return;
      const elapsedSec = (Date.now() - anchor.syncedAtMs) / 1000;
      const next = Math.max(0, anchor.seconds - elapsedSec);
      setClientTime(next);
    }, 100);

    return () => clearInterval(interval);
  }, [activeGame, publicState]);

  const handleStart = async () => {
    if (!selectedGameId) return;
    const config = JSON.stringify({ difficulty, durationSeconds });
    await startGame(selectedGameId, config);
  };

  const handleToggleReady = async () => {
    const currentPlayer = players.find((p) => p.playerId === playerId);
    if (currentPlayer) {
      await toggleReady(!currentPlayer.isReady);
    }
  };

  const handleLeave = async () => {
    await leaveLobby();
    navigate({ to: "/" });
  };

  const handleBackToLobby = () => {
    clearFinishedResult();
    setClientTime(null);
  };

  const canStart = players.length > 0 && players.every((p) => p.isReady);
  const currentPlayer = players.find((p) => p.playerId === playerId);
  const isHost = currentPlayer?.isHost ?? false;
  const isSpectating =
    currentPlayer?.role === "SPECTATING" || privateState?.phase === "waiting";

  const screen = getScreen(
    lobbyId,
    activeGame,
    Boolean(lastFinishedPublicState),
    publicState?.phase ?? privateState?.phase ?? null,
    isSpectating,
  );

  const displayTime =
    clientTime !== null
      ? Math.ceil(clientTime)
      : (publicState?.secondsRemaining ?? privateState?.secondsRemaining ?? 3);

  const results = lastFinishedPublicState;

  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-bold text-foreground">Syncro Demo</h1>
        <ConnectionStatusBadge />
      </div>

      {lastError && screen === "lobby" && (
        <div className="flex items-center justify-between rounded-md border border-destructive/30 bg-destructive/10 px-4 py-3 text-sm text-destructive">
          <span>{lastError}</span>
          <Button variant="ghost" size="sm" onClick={clearError}>
            Dismiss
          </Button>
        </div>
      )}

      {screen === "lobby" && (
        <LobbyView
          currentPlayerId={playerId ?? undefined}
          inviteCode={inviteCode}
          players={players.map((p) => ({
            id: p.playerId,
            name: p.userName || p.playerId,
            isReady: p.isReady,
            isHost: p.isHost,
          }))}
          games={AVAILABLE_GAMES}
          selectedGameId={selectedGameId}
          onSelectGame={setSelectedGameId}
          onToggleReady={handleToggleReady}
          onStart={handleStart}
          onLeave={handleLeave}
          onKickPlayer={(id) => void kickPlayer(id)}
          onTransferHost={(id) => void transferOwnership(id)}
          canStart={canStart && isHost}
          startDisabledReason={
            !canStart ? "All players must be ready to start" : undefined
          }
          renderOptions={
            isHost
              ? () => (
                  <div className="flex flex-col gap-3 pt-2">
                    <div className="flex items-center gap-3">
                      <Label className="w-28 shrink-0">Difficulty</Label>
                      <Select
                        value={difficulty}
                        onValueChange={(v) => setDifficulty(v as Difficulty)}
                      >
                        <SelectTrigger className="w-40">
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          <SelectItem value="easy">Easy (+/–)</SelectItem>
                          <SelectItem value="medium">
                            Medium (+/–/×/÷)
                          </SelectItem>
                          <SelectItem value="hard">Hard (larger)</SelectItem>
                        </SelectContent>
                      </Select>
                    </div>
                    <div className="flex items-center gap-3">
                      <Label className="w-28 shrink-0">Duration (s)</Label>
                      <Input
                        type="number"
                        min={5}
                        max={600}
                        value={durationSeconds}
                        onChange={(e) =>
                          setDurationSeconds(Number(e.target.value))
                        }
                        className="w-28"
                      />
                    </div>
                  </div>
                )
              : undefined
          }
        />
      )}

      {screen === "loading" && (
        <CountdownScreen
          mode="loading"
          title="Joining game…"
          description="Synchronizing state with game server."
        />
      )}

      {screen === "countdown" && (
        <CountdownScreen
          mode="countdown"
          title="Get ready!"
          description={`${difficulty} · ${durationSeconds}s`}
          seconds={displayTime}
          totalSeconds={3}
        />
      )}

      {screen === "spectating" && (
        <Card>
          <CardHeader className="flex flex-row items-center justify-between space-y-0">
            <CardTitle>Spectating Live Match ({displayTime}s left)</CardTitle>
            <Button variant="outline" size="sm" onClick={handleLeave}>
              Leave Lobby
            </Button>
          </CardHeader>
          <CardContent>
            {publicState && publicState.leaderboard.length > 0 ? (
              <LeaderboardTable
                entries={publicState.leaderboard.map((e, i) => ({
                  rank: i + 1,
                  playerId: e.playerId,
                  playerName: e.playerName,
                  score: e.correctAnswers,
                  avgTimeMs: e.avgAnswerTimeMs ?? undefined,
                }))}
              />
            ) : (
              <p className="text-center text-muted-foreground py-4">
                Waiting for live scores…
              </p>
            )}
          </CardContent>
        </Card>
      )}

      {screen === "game" && (
        <ArithmeticGamePanel
          displaySeconds={displayTime}
          isHost={isHost}
          onAbort={() => void abortGame()}
        />
      )}

      {screen === "results" && (
        <EndScreenLayout
          title="Time's up!"
          subtitle="Final leaderboard"
          footer={
            <Button className="w-full" onClick={handleBackToLobby}>
              Back to Lobby
            </Button>
          }
        >
          {results && results.leaderboard.length > 0 ? (
            <LeaderboardTable
              entries={results.leaderboard.map((e, i) => ({
                rank: i + 1,
                playerId: e.playerId,
                playerName: e.playerName,
                score: e.correctAnswers,
                avgTimeMs: e.avgAnswerTimeMs ?? undefined,
                highlight: e.playerId === playerId,
              }))}
            />
          ) : (
            <p className="text-center text-muted-foreground py-4">
              No results.
            </p>
          )}
        </EndScreenLayout>
      )}

      <GameDebugPanel />
    </div>
  );
}

type Screen =
  | "home"
  | "lobby"
  | "loading"
  | "countdown"
  | "spectating"
  | "game"
  | "results";

function getScreen(
  lobbyId: string | null,
  activeGame: { status: string } | null,
  hasFinishedResult: boolean,
  phase: string | null,
  isSpectating: boolean,
): Screen {
  if (!lobbyId) return "home";
  if (!activeGame) return hasFinishedResult ? "results" : "lobby";
  if (isSpectating) return "spectating";
  if (!phase) return "loading";
  if (phase === "countdown") return "countdown";
  return "game";
}
