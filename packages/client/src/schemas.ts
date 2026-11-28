import { z } from "zod";

// ---------------------------------------------------------------------------
// Enumerations (SCREAMING_SNAKE_CASE — matches backend EnumerationJsonConverter)
// ---------------------------------------------------------------------------

export const SyncroReasonCodes = {
  Ok: "OK",
  NotOwner: "NOT_OWNER",
  Conflict: "CONFLICT",
  NotFound: "NOT_FOUND",
  Unauthorized: "UNAUTHORIZED",
  InvalidRequest: "INVALID_REQUEST",
  RateLimited: "RATE_LIMITED",
  GameError: "GAME_ERROR",
  ServiceUnavailable: "SERVICE_UNAVAILABLE",
  Banned: "BANNED",
} as const;
export type SyncroReasonCode =
  | (typeof SyncroReasonCodes)[keyof typeof SyncroReasonCodes]
  | (string & {});

export const SyncroGameStatuses = {
  Running: "RUNNING",
  Paused: "PAUSED",
  Finished: "FINISHED",
  Aborted: "ABORTED",
} as const;
export type SyncroGameStatus =
  | (typeof SyncroGameStatuses)[keyof typeof SyncroGameStatuses]
  | (string & {});

export const LobbyPlayerRoles = {
  Playing: "PLAYING",
  Spectating: "SPECTATING",
  Waiting: "WAITING",
} as const;
export type LobbyPlayerRole =
  | (typeof LobbyPlayerRoles)[keyof typeof LobbyPlayerRoles]
  | (string & {});

// ---------------------------------------------------------------------------
// Connection / Directory
// ---------------------------------------------------------------------------

export const SyncroConnectionInfoSchema = z.object({
  serverBaseUrl: z.string(),
  connectionToken: z.string(),
  lobbyId: z.string(),
  expiresUtc: z.string(),
  playerId: z.string(),
  isGuest: z.boolean(),
});
export type SyncroConnectionInfo = z.infer<typeof SyncroConnectionInfoSchema>;

export const CreateLobbyResponseSchema = z.object({
  connection: SyncroConnectionInfoSchema,
  inviteCode: z.string(),
});
export type CreateLobbyResponse = z.infer<typeof CreateLobbyResponseSchema>;

export const DirectoryServerResponseSchema = z.object({
  connection: SyncroConnectionInfoSchema,
  inviteCode: z.string().nullable().optional(),
});
export type DirectoryServerResponse = z.infer<
  typeof DirectoryServerResponseSchema
>;

// ---------------------------------------------------------------------------
// Common results
// ---------------------------------------------------------------------------

export const CommandResultSchema = z.object({
  success: z.boolean(),
  reasonCode: z.string(),
  message: z.string().nullable().optional(),
  retryAfterMs: z.number().nullable().optional(),
  payload: z.unknown().nullable().optional(),
});
export type CommandResult = z.infer<typeof CommandResultSchema>;

export const ActionAckSchema = z.object({
  accepted: z.boolean(),
  reasonCode: z.string(),
  revision: z.number(),
  retryAfterMs: z.number().nullable().optional(),
  errorCode: z.string().nullable().optional(),
  message: z.string().nullable().optional(),
});
export type ActionAck = z.infer<typeof ActionAckSchema>;

// ---------------------------------------------------------------------------
// Lobby / Players
// ---------------------------------------------------------------------------

export const LobbyPlayerSchema = z.object({
  playerId: z.string(),
  userName: z.string().nullable().optional(),
  isHost: z.boolean(),
  role: z.string(),
  joinedAt: z.string(),
  isReady: z.boolean().default(false),
});
export type LobbyPlayer = z.infer<typeof LobbyPlayerSchema>;

// ---------------------------------------------------------------------------
// Games
// ---------------------------------------------------------------------------

export const ActiveLobbyGameSchema = z.object({
  gameId: z.string(),
  gameType: z.string(),
  status: z.string(),
  revision: z.number(),
  playerIds: z.array(z.string()).nullable().optional(),
});
export type ActiveLobbyGame = z.infer<typeof ActiveLobbyGameSchema>;

export const LobbyGameInfoSchema = z.object({
  gameId: z.string(),
  gameType: z.string(),
  status: z.string(),
  startedAt: z.string(),
});
export type LobbyGameInfo = z.infer<typeof LobbyGameInfoSchema>;

export const LobbyGamesSnapshotSchema = z.object({
  lobbyId: z.string(),
  activeGame: ActiveLobbyGameSchema.nullable(),
  games: z.array(LobbyGameInfoSchema),
});
export type LobbyGamesSnapshot = z.infer<typeof LobbyGamesSnapshotSchema>;

// ---------------------------------------------------------------------------
// Game events
// ---------------------------------------------------------------------------

export const GameEventSchema = z.object({
  eventType: z.string(),
  payload: z.unknown().nullable().optional(),
});
export type GameEvent = z.infer<typeof GameEventSchema>;

export const GameEventRecordSchema = z.object({
  revision: z.number(),
  events: z.array(GameEventSchema),
});
export type GameEventRecord = z.infer<typeof GameEventRecordSchema>;

export const GetGameEventsResponseSchema = z.object({
  gameId: z.string(),
  records: z.array(GameEventRecordSchema),
});
export type GetGameEventsResponse = z.infer<typeof GetGameEventsResponseSchema>;

// ---------------------------------------------------------------------------
// Full state
// ---------------------------------------------------------------------------

export const FullStateResponseSchema = z.object({
  gameId: z.string(),
  revision: z.number(),
  publicState: z.unknown().nullable().optional(),
  privateState: z.unknown().nullable().optional(),
});
export type FullStateResponse = z.infer<typeof FullStateResponseSchema>;

// ---------------------------------------------------------------------------
// SignalR server-sent events
// ---------------------------------------------------------------------------

export const PublicStateUpdatedSchema = z.object({
  lobbyId: z.string(),
  gameId: z.string(),
  gameType: z.string(),
  revision: z.number(),
  state: z.unknown(),
});
export type PublicStateUpdated = z.infer<typeof PublicStateUpdatedSchema>;

export const PrivateStateUpdatedSchema = z.object({
  lobbyId: z.string(),
  gameId: z.string(),
  gameType: z.string(),
  revision: z.number(),
  state: z.unknown(),
});
export type PrivateStateUpdated = z.infer<typeof PrivateStateUpdatedSchema>;

export const PublicStatePendingSchema = z.object({
  lobbyId: z.string(),
  gameId: z.string(),
});
export type PublicStatePending = z.infer<typeof PublicStatePendingSchema>;

export const GameInProgressSchema = z.object({
  lobbyId: z.string(),
  gameId: z.string(),
  gameType: z.string(),
});
export type GameInProgress = z.infer<typeof GameInProgressSchema>;

export const LobbyPlayersUpdatedSchema = z.object({
  lobbyId: z.string(),
  players: z.array(LobbyPlayerSchema),
});
export type LobbyPlayersUpdated = z.infer<typeof LobbyPlayersUpdatedSchema>;

export const LobbyGamesUpdatedSchema = z.object({
  snapshot: LobbyGamesSnapshotSchema,
});
export type LobbyGamesUpdated = z.infer<typeof LobbyGamesUpdatedSchema>;

export const PlayerLeftSchema = z.object({
  lobbyId: z.string(),
  playerId: z.string(),
});
export type PlayerLeft = z.infer<typeof PlayerLeftSchema>;

export const PlayerKickedSchema = z.object({
  lobbyId: z.string(),
  kickedBy: z.string(),
  kickedPlayerId: z.string(),
});
export type PlayerKicked = z.infer<typeof PlayerKickedSchema>;

export const GameAbortedSchema = z.object({
  lobbyId: z.string(),
  gameId: z.string(),
  abortedByPlayerId: z.string(),
});
export type GameAborted = z.infer<typeof GameAbortedSchema>;

export const GameFinishedSchema = z.object({
  lobbyId: z.string(),
  gameId: z.string(),
});
export type GameFinished = z.infer<typeof GameFinishedSchema>;

export const GameEventsEmittedSchema = z.object({
  lobbyId: z.string(),
  gameId: z.string(),
  revision: z.number(),
  events: z.array(GameEventSchema),
});
export type GameEventsEmitted = z.infer<typeof GameEventsEmittedSchema>;
