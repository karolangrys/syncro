import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "./ui/table.js";
import { useSyncroTranslation } from "../lib/i18n.js";

export interface LeaderboardEntry {
  rank: number;
  playerId: string;
  playerName: string;
  score: number | string;
  avgTimeMs?: number;
  highlight?: boolean;
}

export interface LeaderboardTableProps {
  entries: LeaderboardEntry[];
}

export function LeaderboardTable({ entries }: LeaderboardTableProps) {
  const { t } = useSyncroTranslation();
  const showAvgTime = entries.some((e) => e.avgTimeMs !== undefined);

  return (
    <Table>
      <TableHeader>
        <TableRow>
          <TableHead className="w-16">{t("leaderboard.rank")}</TableHead>
          <TableHead>{t("leaderboard.player")}</TableHead>
          <TableHead className="text-right">{t("leaderboard.score")}</TableHead>
          {showAvgTime && (
            <TableHead className="text-right">{t("leaderboard.avgTime")}</TableHead>
          )}
        </TableRow>
      </TableHeader>
      <TableBody>
        {entries.map((entry) => (
          <TableRow
            key={entry.playerId}
            className={
              entry.highlight ? "bg-primary/10 font-semibold" : undefined
            }
          >
            <TableCell>{entry.rank}</TableCell>
            <TableCell>{entry.playerName}</TableCell>
            <TableCell className="text-right">{entry.score}</TableCell>
            {showAvgTime && (
              <TableCell className="text-right">
                {entry.avgTimeMs !== undefined
                  ? `${(entry.avgTimeMs / 1000).toFixed(2)}s`
                  : "—"}
              </TableCell>
            )}
          </TableRow>
        ))}
      </TableBody>
    </Table>
  );
}
