import { useSyncroConnectionStatus, type ConnectionStatus } from "@syncro/react";
import { Badge } from "./ui/badge.js";
import { useSyncroTranslation } from "../lib/i18n.js";

const statusColors: Record<ConnectionStatus, string> = {
  disconnected: "bg-muted text-muted-foreground border-border",
  connecting: "bg-yellow-500/15 text-yellow-700 dark:text-yellow-400 border-yellow-500/30",
  connected: "bg-emerald-500/15 text-emerald-700 dark:text-emerald-400 border-emerald-500/30",
  reconnecting: "bg-orange-500/15 text-orange-700 dark:text-orange-400 border-orange-500/30",
  error: "bg-destructive/15 text-destructive border-destructive/30",
};

export function ConnectionStatusBadge() {
  const { t } = useSyncroTranslation();
  const connectionStatus = useSyncroConnectionStatus();

  return (
    <Badge variant="outline" className={statusColors[connectionStatus]}>
      {t(`connectionStatus.${connectionStatus}`)}
    </Badge>
  );
}
