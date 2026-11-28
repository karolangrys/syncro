import * as React from "react";
import { useSyncro } from "@syncro/react";
import { Card, CardHeader, CardTitle, CardContent } from "./ui/card.js";
import { Input } from "./ui/input.js";
import { Button } from "./ui/button.js";
import { useSyncroTranslation } from "../lib/i18n.js";

export function CreateLobbyCard() {
  const { t } = useSyncroTranslation();
  const { createLobby, connectionStatus } = useSyncro();
  const [playerName, setPlayerName] = React.useState("");
  const [loading, setLoading] = React.useState(false);

  const handleCreate = async (e?: React.FormEvent) => {
    e?.preventDefault();
    if (loading || connectionStatus === "connected") return;
    setLoading(true);
    try {
      await createLobby(playerName.trim() || undefined);
    } finally {
      setLoading(false);
    }
  };

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t("createLobby.title")}</CardTitle>
      </CardHeader>
      <CardContent>
        <form onSubmit={handleCreate} className="flex flex-col gap-3">
          <Input
            placeholder={t("createLobby.playerNamePlaceholder")}
            value={playerName}
            maxLength={32}
            onChange={(e) => setPlayerName(e.target.value)}
          />
          <Button
            type="submit"
            className="w-full"
            disabled={loading || connectionStatus === "connected"}
          >
            {t("createLobby.button")}
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}
