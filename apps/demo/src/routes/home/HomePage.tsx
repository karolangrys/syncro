import { useEffect } from "react";
import { useNavigate } from "@tanstack/react-router";
import { useSyncro } from "@syncro/react";
import {
  Button,
  CreateLobbyCard,
  JoinByInviteCard,
  ConnectionStatusBadge,
} from "@syncro/ui";

export function HomePage() {
  const navigate = useNavigate();
  const { lobbyId, lastError, clearError } = useSyncro();

  useEffect(() => {
    if (lobbyId) {
      navigate({ to: "/lobby" });
    }
  }, [lobbyId, navigate]);

  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-bold text-foreground">Syncro Demo</h1>
        <ConnectionStatusBadge />
      </div>

      {lastError && (
        <div className="flex items-center justify-between rounded-md border border-destructive/30 bg-destructive/10 px-4 py-3 text-sm text-destructive">
          <span>{lastError}</span>
          <Button variant="ghost" size="sm" onClick={clearError}>
            Dismiss
          </Button>
        </div>
      )}

      <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
        <CreateLobbyCard />
        <JoinByInviteCard />
      </div>
    </div>
  );
}
