import { useSyncro } from "@syncro/react";
import { Card, CardHeader, CardTitle, CardContent } from "./ui/card.js";
import { useSyncroTranslation } from "../lib/i18n.js";

export function GameDebugPanel() {
  const { t } = useSyncroTranslation();
  const { lobbyId, activeGame, lastError } = useSyncro();

  return (
    <Card className="font-mono text-xs">
      <CardHeader className="pb-2">
        <CardTitle className="text-sm">{t("gameDebug.title")}</CardTitle>
      </CardHeader>
      <CardContent>
        <div className="space-y-1">
          <div>
            <span className="text-muted-foreground">{t("gameDebug.lobbyId")}:</span>{" "}
            <span className="text-foreground">{lobbyId ?? "—"}</span>
          </div>
          <div>
            <span className="text-muted-foreground">{t("gameDebug.gameId")}:</span>{" "}
            <span className="text-foreground">{activeGame?.gameId ?? "—"}</span>
          </div>
          <div>
            <span className="text-muted-foreground">{t("gameDebug.gameType")}:</span>{" "}
            <span className="text-foreground">{activeGame?.gameType ?? "—"}</span>
          </div>
          <div>
            <span className="text-muted-foreground">{t("gameDebug.revision")}:</span>{" "}
            <span className="text-foreground">{activeGame?.revision ?? "—"}</span>
          </div>
          {lastError && (
            <div>
              <span className="text-destructive font-semibold">{t("gameDebug.lastError")}:</span>{" "}
              <span className="text-destructive">{lastError}</span>
            </div>
          )}
        </div>
      </CardContent>
    </Card>
  );
}
