import * as React from "react";
import { useSyncro } from "@syncro/react";
import { Card, CardHeader, CardTitle, CardContent } from "./ui/card.js";
import { Input } from "./ui/input.js";
import { Button } from "./ui/button.js";
import { useSyncroTranslation } from "../lib/i18n.js";

export function JoinByInviteCard() {
  const { t } = useSyncroTranslation();
  const { joinByInviteCode, connectionStatus } = useSyncro();
  const [inviteCode, setInviteCode] = React.useState("");
  const [playerName, setPlayerName] = React.useState("");
  const [loading, setLoading] = React.useState(false);

  const handleJoin = async (e?: React.FormEvent) => {
    e?.preventDefault();
    const trimmedCode = inviteCode.trim();
    if (!trimmedCode || loading || connectionStatus === "connected") return;
    setLoading(true);
    try {
      await joinByInviteCode(trimmedCode, playerName.trim() || undefined);
    } finally {
      setLoading(false);
    }
  };

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t("joinLobby.title")}</CardTitle>
      </CardHeader>
      <CardContent>
        <form onSubmit={handleJoin} className="flex flex-col gap-3">
          <Input
            placeholder={t("createLobby.playerNamePlaceholder")}
            value={playerName}
            maxLength={32}
            onChange={(e) => setPlayerName(e.target.value)}
          />
          <Input
            placeholder={t("joinLobby.inviteCodePlaceholder")}
            value={inviteCode}
            maxLength={8}
            className="uppercase font-mono tracking-wider"
            onChange={(e) => setInviteCode(e.target.value.toUpperCase())}
          />
          <Button
            type="submit"
            className="w-full"
            disabled={loading || !inviteCode.trim() || connectionStatus === "connected"}
          >
            {t("joinLobby.button")}
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}
