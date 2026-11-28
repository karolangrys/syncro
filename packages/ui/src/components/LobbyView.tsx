import * as React from "react";
import { Card, CardContent, CardHeader, CardTitle } from "./ui/card.js";
import { Button } from "./ui/button.js";
import { Badge } from "./ui/badge.js";
import { Input } from "./ui/input.js";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "./ui/select.js";
import { Copy, Check, Crown, LogOut, Trash2 } from "lucide-react";
import { useSyncroTranslation } from "../lib/i18n.js";

export interface Player {
  id: string;
  name: string;
  avatarUrl?: string;
  isReady: boolean;
  isHost?: boolean;
}

export interface Game {
  id: string;
  label: string;
  description?: string;
}

export interface LobbyViewProps {
  players: Player[];
  games: Game[];
  selectedGameId?: string;
  onSelectGame: (gameId: string) => void;
  onToggleReady: () => void;
  onStart: () => void;
  onLeave?: () => void;
  onKickPlayer?: (playerId: string) => void;
  onTransferHost?: (playerId: string) => void;
  canStart: boolean;
  startDisabledReason?: string;
  renderOptions?: (ctx: { gameId: string | undefined }) => React.ReactNode;
  currentPlayerId?: string;
  inviteCode?: string | null;
}

export function LobbyView({
  players,
  games,
  selectedGameId,
  onSelectGame,
  onToggleReady,
  onStart,
  onLeave,
  onKickPlayer,
  onTransferHost,
  canStart,
  startDisabledReason,
  renderOptions,
  currentPlayerId,
  inviteCode,
}: LobbyViewProps) {
  const { t } = useSyncroTranslation();
  const currentPlayer = players.find((p) => p.id === currentPlayerId);
  const [copied, setCopied] = React.useState(false);

  const handleCopy = () => {
    if (!inviteCode) return;
    navigator.clipboard.writeText(inviteCode).then(() => {
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    });
  };

  return (
    <div className="flex flex-col gap-6">
      <Card>
        <CardHeader className="flex flex-row items-center justify-between space-y-0">
          <CardTitle>{t("lobbyView.title")}</CardTitle>
          {onLeave && (
            <Button variant="outline" size="sm" onClick={onLeave}>
              <LogOut className="h-4 w-4 mr-1.5" />
              {t("lobbyView.leaveLobby")}
            </Button>
          )}
        </CardHeader>
        <CardContent className="flex flex-col gap-5">
          {inviteCode && (
            <div>
              <h3 className="text-sm font-medium mb-2">
                {t("joinLobby.inviteCodePlaceholder")}
              </h3>
              <div className="flex gap-2">
                <Input
                  readOnly
                  value={inviteCode}
                  className="font-mono tracking-widest text-center"
                />
                <Button
                  variant="outline"
                  size="icon"
                  onClick={handleCopy}
                  title={copied ? t("lobbyView.copied") : t("lobbyView.copyInviteCode")}
                >
                  {copied ? (
                    <Check className="h-4 w-4 text-emerald-600" />
                  ) : (
                    <Copy className="h-4 w-4" />
                  )}
                </Button>
              </div>
            </div>
          )}

          <div>
            <h3 className="text-sm font-medium mb-2">
              {t("lobbyView.playersHeading")} ({players.length})
            </h3>
            <ul className="flex flex-col gap-2">
              {players.map((player) => {
                const isSelf = player.id === currentPlayerId;
                return (
                  <li
                    key={player.id}
                    className="flex items-center gap-2 rounded-md border px-3 py-2"
                  >
                    {player.isHost && (
                      <Badge className="bg-amber-500 text-white hover:bg-amber-500">
                        {t("lobbyView.hostBadge")}
                      </Badge>
                    )}
                    <span className="font-medium truncate">
                      {player.name}
                      {isSelf && (
                        <span className="ml-1.5 text-xs text-muted-foreground">
                          {t("lobbyView.youSuffix")}
                        </span>
                      )}
                    </span>
                    <Badge
                      variant={player.isReady ? "default" : "outline"}
                      className="ml-auto shrink-0"
                    >
                      {player.isReady
                        ? t("lobbyView.readyBadge")
                        : t("lobbyView.notReadyBadge")}
                    </Badge>
                    {currentPlayer?.isHost && !isSelf && onTransferHost && (
                      <Button
                        variant="ghost"
                        size="icon"
                        className="h-7 w-7"
                        onClick={() => onTransferHost(player.id)}
                        title={t("lobbyView.makeHost")}
                      >
                        <Crown className="h-4 w-4 text-amber-500" />
                      </Button>
                    )}
                    {currentPlayer?.isHost && !isSelf && onKickPlayer && (
                      <Button
                        variant="ghost"
                        size="icon"
                        className="text-destructive h-7 w-7"
                        onClick={() => onKickPlayer(player.id)}
                        title={t("lobbyView.kickPlayer")}
                      >
                        <Trash2 className="h-4 w-4" />
                      </Button>
                    )}
                  </li>
                );
              })}
            </ul>
          </div>

          {currentPlayer?.isHost ? (
            <>
              <div>
                <h3 className="text-sm font-medium mb-2">
                  {t("lobbyView.gameHeading")}
                </h3>
                <Select value={selectedGameId} onValueChange={onSelectGame}>
                  <SelectTrigger>
                    <SelectValue placeholder={t("lobbyView.selectGamePlaceholder")} />
                  </SelectTrigger>
                  <SelectContent>
                    {games.map((game) => (
                      <SelectItem key={game.id} value={game.id}>
                        {game.label}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>

              {renderOptions && (
                <div>{renderOptions({ gameId: selectedGameId })}</div>
              )}
            </>
          ) : (
            <div>
              <h3 className="text-sm font-medium mb-2">
                {t("lobbyView.gameHeading")}
              </h3>
              <div className="p-3 border rounded-md bg-muted/50 text-sm">
                {games.find((g) => g.id === selectedGameId)?.label ??
                  games[0]?.label ??
                  "—"}
              </div>
            </div>
          )}

          <div className="flex flex-wrap gap-2 pt-1">
            <Button
              variant={currentPlayer?.isReady ? "secondary" : "default"}
              onClick={onToggleReady}
              className="min-w-28"
            >
              {currentPlayer?.isReady
                ? t("lobbyView.markUnready")
                : t("lobbyView.markReady")}
            </Button>
            {currentPlayer?.isHost && (
              <Button
                onClick={onStart}
                disabled={!canStart}
                title={startDisabledReason}
              >
                {t("lobbyView.startGame")}
              </Button>
            )}
          </div>
          {currentPlayer?.isHost && startDisabledReason && !canStart && (
            <p className="text-sm text-muted-foreground">
              {startDisabledReason}
            </p>
          )}
        </CardContent>
      </Card>
    </div>
  );
}
