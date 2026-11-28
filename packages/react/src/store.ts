import { create } from "zustand";
import { persist, createJSONStorage } from "zustand/middleware";
import type {
  ActiveLobbyGame,
  GameEventRecord,
  LobbyGameInfo,
  LobbyGamesSnapshot,
  LobbyPlayer,
} from "@syncro/client";

export type ConnectionStatus =
  | "disconnected"
  | "connecting"
  | "connected"
  | "reconnecting"
  | "error";

export interface SyncroState {
  connectionStatus: ConnectionStatus;
  lobbyId: string | null;
  playerId: string | null;
  userName: string | null;
  isGuest: boolean | null;
  inviteCode: string | null;
  players: LobbyPlayer[];
  activeGame: ActiveLobbyGame | null;
  games: LobbyGameInfo[];
  publicState: unknown;
  privateState: unknown;
  lastPublicRevision: number;
  lastPrivateRevision: number;
  lastFinishedGameId: string | null;
  lastFinishedPublicState: unknown;
  lastError: string | null;
  serverBaseUrl: string | null;
  recentEvents: GameEventRecord[];

  setConnectionStatus: (status: ConnectionStatus) => void;
  setLobbyInfo: (info: {
    lobbyId: string;
    playerId: string;
    userName?: string | null;
    isGuest: boolean;
    inviteCode?: string | null;
    serverBaseUrl: string;
  }) => void;
  setPlayers: (players: LobbyPlayer[]) => void;
  setGames: (snapshot: LobbyGamesSnapshot) => void;
  setActiveGame: (game: ActiveLobbyGame | null) => void;
  applyPublicState: (gameId: string, gameType: string, revision: number, state: unknown) => void;
  applyPrivateState: (gameId: string, revision: number, state: unknown) => void;
  markGameFinished: (gameId: string) => void;
  markGameAborted: (gameId: string) => void;
  clearFinishedResult: () => void;
  appendGameEvents: (revision: number, events: GameEventRecord["events"]) => void;
  setLastError: (error: string | null) => void;
  reset: (preserveError?: string | null) => void;
}

export const useSyncroStore = create<SyncroState>()(
  persist(
    (set) => ({
      connectionStatus: "disconnected",
      lobbyId: null,
      playerId: null,
      userName: null,
      isGuest: null,
      inviteCode: null,
      players: [],
      activeGame: null,
      games: [],
      publicState: null,
      privateState: null,
      lastPublicRevision: -1,
      lastPrivateRevision: -1,
      lastFinishedGameId: null,
      lastFinishedPublicState: null,
      lastError: null,
      serverBaseUrl: null,
      recentEvents: [],

      setConnectionStatus: (status) => set({ connectionStatus: status }),

      setLobbyInfo: ({ lobbyId, playerId, userName, isGuest, inviteCode, serverBaseUrl }) =>
        set((prev) => ({
          lobbyId,
          playerId,
          userName: userName !== undefined ? userName : prev.userName,
          isGuest,
          inviteCode: inviteCode !== undefined ? inviteCode : prev.inviteCode,
          serverBaseUrl,
        })),

      setPlayers: (players) => set({ players }),

      setGames: (snapshot) =>
        set((prev) => {
          const isNewGame =
            snapshot.activeGame != null &&
            snapshot.activeGame.gameId !== prev.activeGame?.gameId;
          return {
            activeGame: snapshot.activeGame,
            games: snapshot.games,
            ...(isNewGame
              ? {
                  lastPublicRevision: -1,
                  lastPrivateRevision: -1,
                  publicState: null,
                  privateState: null,
                  lastFinishedGameId: null,
                  lastFinishedPublicState: null,
                  recentEvents: [],
                }
              : {}),
          };
        }),

      setActiveGame: (game) =>
        set((prev) => {
          const isNewGame = game != null && game.gameId !== prev.activeGame?.gameId;
          return {
            activeGame: game,
            ...(isNewGame
              ? {
                  lastPublicRevision: -1,
                  lastPrivateRevision: -1,
                  publicState: null,
                  privateState: null,
                  lastFinishedGameId: null,
                  lastFinishedPublicState: null,
                  recentEvents: [],
                }
              : {}),
          };
        }),

      applyPublicState: (gameId, gameType, revision, state) =>
        set((prev) => {
          if (
            prev.activeGame &&
            prev.activeGame.gameId === gameId &&
            revision < prev.lastPublicRevision
          ) {
            return prev;
          }

          const updatedActive: ActiveLobbyGame = prev.activeGame?.gameId === gameId
            ? { ...prev.activeGame, revision: Math.max(prev.activeGame.revision, revision) }
            : { gameId, gameType, status: "RUNNING", revision };

          return {
            activeGame: updatedActive,
            publicState: state,
            lastPublicRevision: revision,
          };
        }),

      applyPrivateState: (gameId, revision, state) =>
        set((prev) => {
          if (
            prev.activeGame &&
            prev.activeGame.gameId === gameId &&
            revision < prev.lastPrivateRevision
          ) {
            return prev;
          }
          return {
            privateState: state,
            lastPrivateRevision: revision,
          };
        }),

      markGameFinished: (gameId) =>
        set((prev) => ({
          lastFinishedGameId: gameId,
          lastFinishedPublicState: prev.publicState ?? prev.lastFinishedPublicState,
          activeGame: null,
          publicState: null,
          privateState: null,
          lastPublicRevision: -1,
          lastPrivateRevision: -1,
        })),

      markGameAborted: (_gameId) =>
        set({
          activeGame: null,
          publicState: null,
          privateState: null,
          lastPublicRevision: -1,
          lastPrivateRevision: -1,
          lastFinishedGameId: null,
          lastFinishedPublicState: null,
        }),

      clearFinishedResult: () =>
        set({
          lastFinishedGameId: null,
          lastFinishedPublicState: null,
        }),

      appendGameEvents: (revision, events) =>
        set((prev) => ({
          recentEvents: [...prev.recentEvents.slice(-49), { revision, events }],
        })),

      setLastError: (error) => set({ lastError: error }),

      reset: (preserveError = null) =>
        set({
          connectionStatus: "disconnected",
          lobbyId: null,
          playerId: null,
          isGuest: null,
          inviteCode: null,
          players: [],
          activeGame: null,
          games: [],
          publicState: null,
          privateState: null,
          lastPublicRevision: -1,
          lastPrivateRevision: -1,
          lastFinishedGameId: null,
          lastFinishedPublicState: null,
          lastError: preserveError,
          serverBaseUrl: null,
          recentEvents: [],
        }),
    }),
    {
      name: "syncro-session",
      storage: createJSONStorage(() => localStorage),
      partialize: (state) => ({
        lobbyId: state.lobbyId,
        playerId: state.playerId,
        userName: state.userName,
        isGuest: state.isGuest,
        inviteCode: state.inviteCode,
        serverBaseUrl: state.serverBaseUrl,
      }),
    },
  ),
);
