import { useCallback, useEffect } from "react";
import {
  SyncroDirectoryError,
  SyncroHubClient,
  SyncroReasonCodes,
  type ActionAck,
  type GetGameEventsResponse,
  type TypedGameHandle,
} from "@syncro/client";
import { useSyncroStore, type ConnectionStatus } from "./store.js";
import { useSyncroContext } from "./context.js";

const TOKEN_REFRESH_SKEW_MS = 30_000;
let autoResumeInFlight: Promise<void> | null = null;

export function useSyncroConnectionStatus(): ConnectionStatus {
  return useSyncroStore((s) => s.connectionStatus);
}

export function useSyncro() {
  const store = useSyncroStore();
  const { directoryClient, hubClientRef, tokenLeaseRef, registry } =
    useSyncroContext();

  const parseAndApplyFullState = useCallback(
    async (hub: SyncroHubClient, lobbyId: string, gameId: string, gameType?: string) => {
      const full = await hub.fetchFullState(lobbyId, gameId);
      if (!full) return;

      const resolvedType =
        gameType ?? useSyncroStore.getState().activeGame?.gameType ?? "";
      const def = resolvedType ? registry.getDefinition(resolvedType) : undefined;

      if (full.publicState !== undefined && full.publicState !== null) {
        if (def) {
          const parsed = def.publicState.safeParse(full.publicState);
          if (parsed.success) {
            useSyncroStore
              .getState()
              .applyPublicState(gameId, resolvedType, full.revision, parsed.data);
          } else {
            useSyncroStore.getState().setLastError(parsed.error.message);
          }
        } else {
          useSyncroStore
            .getState()
            .applyPublicState(gameId, resolvedType, full.revision, full.publicState);
        }
      }

      if (full.privateState !== undefined && full.privateState !== null) {
        if (def?.privateState) {
          const parsed = def.privateState.safeParse(full.privateState);
          if (parsed.success) {
            useSyncroStore
              .getState()
              .applyPrivateState(gameId, full.revision, parsed.data);
          } else {
            useSyncroStore.getState().setLastError(parsed.error.message);
          }
        } else {
          useSyncroStore
            .getState()
            .applyPrivateState(gameId, full.revision, full.privateState);
        }
      }
    },
    [registry],
  );

  const connectHub = useCallback(
    async (serverBaseUrl: string, lobbyId: string) => {
      if (hubClientRef.current) {
        await hubClientRef.current.disconnect().catch(() => {});
        hubClientRef.current = null;
      }

      const resolveFreshToken = async (): Promise<string> => {
        const lease = tokenLeaseRef.current;
        if (lease && Date.now() < lease.expiresAtMs - TOKEN_REFRESH_SKEW_MS) {
          return lease.token;
        }

        const st = useSyncroStore.getState();
        const refreshed = await directoryClient.getServer({
          lobbyId,
          userName: st.userName ?? undefined,
        });

        const expiresAtMs = Date.parse(refreshed.connection.expiresUtc);
        tokenLeaseRef.current = {
          token: refreshed.connection.connectionToken,
          expiresAtMs: Number.isNaN(expiresAtMs)
            ? Date.now() + 60_000
            : expiresAtMs,
        };

        useSyncroStore.getState().setLobbyInfo({
          lobbyId: refreshed.connection.lobbyId,
          playerId: refreshed.connection.playerId,
          isGuest: refreshed.connection.isGuest,
          inviteCode: refreshed.inviteCode ?? st.inviteCode,
          serverBaseUrl: refreshed.connection.serverBaseUrl,
        });

        return refreshed.connection.connectionToken;
      };

      const hub = new SyncroHubClient({
        baseUrl: serverBaseUrl,
        getToken: resolveFreshToken,

        onPublicStateUpdated: (event) => {
          const def = registry.getDefinition(event.gameType);
          if (def) {
            const parsed = def.publicState.safeParse(event.state);
            if (parsed.success) {
              useSyncroStore
                .getState()
                .applyPublicState(
                  event.gameId,
                  event.gameType,
                  event.revision,
                  parsed.data,
                );
            } else {
              useSyncroStore.getState().setLastError(parsed.error.message);
            }
          } else {
            useSyncroStore
              .getState()
              .applyPublicState(
                event.gameId,
                event.gameType,
                event.revision,
                event.state,
              );
          }
        },

        onPrivateStateUpdated: (event) => {
          const def = registry.getDefinition(event.gameType);
          if (def?.privateState) {
            const parsed = def.privateState.safeParse(event.state);
            if (parsed.success) {
              useSyncroStore
                .getState()
                .applyPrivateState(event.gameId, event.revision, parsed.data);
            } else {
              useSyncroStore.getState().setLastError(parsed.error.message);
            }
          } else {
            useSyncroStore
              .getState()
              .applyPrivateState(event.gameId, event.revision, event.state);
          }
        },

        onPublicStatePending: (event) => {
          void parseAndApplyFullState(hub, event.lobbyId, event.gameId);
        },

        onGameInProgress: (event) => {
          useSyncroStore.getState().setActiveGame({
            gameId: event.gameId,
            gameType: event.gameType,
            status: "RUNNING",
            revision: 0,
          });
          void parseAndApplyFullState(
            hub,
            event.lobbyId,
            event.gameId,
            event.gameType,
          );
        },

        onLobbyPlayersUpdated: (event) => {
          useSyncroStore.getState().setPlayers(event.players);
        },

        onLobbyGamesUpdated: (event) => {
          useSyncroStore.getState().setGames(event.snapshot);
        },

        onPlayerKicked: async () => {
          tokenLeaseRef.current = null;
          if (hubClientRef.current === hub) {
            hubClientRef.current = null;
          }
          await hub.disconnect().catch(() => {});
          useSyncroStore
            .getState()
            .reset("You have been kicked from the lobby.");
        },

        onGameAborted: (event) => {
          useSyncroStore.getState().markGameAborted(event.gameId);
        },

        onGameFinished: (event) => {
          useSyncroStore.getState().markGameFinished(event.gameId);
        },

        onGameEventsEmitted: (event) => {
          useSyncroStore
            .getState()
            .appendGameEvents(event.revision, event.events);
        },
      });

      hub.onReconnecting(() => {
        if (!hub.wasStoppedIntentionally) {
          useSyncroStore.getState().setConnectionStatus("reconnecting");
        }
      });

      hub.onReconnected(async () => {
        if (hub.wasStoppedIntentionally) return;
        useSyncroStore.getState().setConnectionStatus("connected");
        try {
          const joinRes = await hub.joinLobby(lobbyId);
          if (!joinRes.success) {
            await hub.disconnect().catch(() => {});
            useSyncroStore
              .getState()
              .reset(joinRes.message ?? joinRes.reasonCode);
            return;
          }
          const active = useSyncroStore.getState().activeGame;
          if (active) {
            await parseAndApplyFullState(
              hub,
              lobbyId,
              active.gameId,
              active.gameType,
            );
          }
        } catch (err) {
          useSyncroStore
            .getState()
            .setLastError(err instanceof Error ? err.message : String(err));
        }
      });

      hub.onClose(async () => {
        // Do NOT auto-reconnect when disconnect() was called intentionally (leaveLobby, kick, unmount, or hub swap)
        if (hub.wasStoppedIntentionally || hubClientRef.current !== hub) {
          return;
        }

        useSyncroStore.getState().setConnectionStatus("error");
        const MAX_RETRIES = 5;

        for (let attempt = 0; attempt < MAX_RETRIES; attempt++) {
          const delayMs = Math.min(1000 * 2 ** attempt, 15_000);
          await new Promise((r) => setTimeout(r, delayMs));

          if (hub.wasStoppedIntentionally || useSyncroStore.getState().lobbyId !== lobbyId) {
            return;
          }

          try {
            const st = useSyncroStore.getState();
            const serverInfo = await directoryClient.getServer({
              lobbyId,
              userName: st.userName ?? undefined,
            });
            const expiresAtMs = Date.parse(serverInfo.connection.expiresUtc);
            tokenLeaseRef.current = {
              token: serverInfo.connection.connectionToken,
              expiresAtMs: Number.isNaN(expiresAtMs)
                ? Date.now() + 60_000
                : expiresAtMs,
            };
            useSyncroStore.getState().setLobbyInfo({
              lobbyId: serverInfo.connection.lobbyId,
              playerId: serverInfo.connection.playerId,
              isGuest: serverInfo.connection.isGuest,
              inviteCode: serverInfo.inviteCode ?? st.inviteCode,
              serverBaseUrl: serverInfo.connection.serverBaseUrl,
            });

            // Connect to serverInfo.connection.serverBaseUrl (supports automatic shard failover re-routing!)
            await connectHub(serverInfo.connection.serverBaseUrl, lobbyId);
            return;
          } catch (err) {
            if (
              err instanceof SyncroDirectoryError &&
              (err.status === 403 || err.status === 404)
            ) {
              tokenLeaseRef.current = null;
              hubClientRef.current = null;
              useSyncroStore.getState().reset(err.message);
              return;
            }
          }
        }

        useSyncroStore.getState().setConnectionStatus("disconnected");
      });

      hubClientRef.current = hub;
      useSyncroStore.getState().setConnectionStatus("connecting");
      await hub.connect();
      useSyncroStore.getState().setConnectionStatus("connected");

      const joinRes = await hub.joinLobby(lobbyId);
      if (!joinRes.success) {
        tokenLeaseRef.current = null;
        if (hubClientRef.current === hub) {
          hubClientRef.current = null;
        }
        await hub.disconnect().catch(() => {});
        const msg =
          joinRes.reasonCode === SyncroReasonCodes.Banned
            ? "You are banned from this lobby."
            : joinRes.message ?? joinRes.reasonCode;
        useSyncroStore.getState().reset(msg);
        throw new Error(msg);
      }
    },
    [directoryClient, hubClientRef, parseAndApplyFullState, registry, tokenLeaseRef],
  );

  const createLobby = useCallback(
    async (userName?: string, opts?: { throwOnError?: boolean }) => {
      try {
        useSyncroStore.getState().setLastError(null);
        const result = await directoryClient.createLobby(userName);
        const { connection, inviteCode } = result;
        const expiresAtMs = Date.parse(connection.expiresUtc);
        tokenLeaseRef.current = {
          token: connection.connectionToken,
          expiresAtMs: Number.isNaN(expiresAtMs)
            ? Date.now() + 60_000
            : expiresAtMs,
        };

        useSyncroStore.getState().setLobbyInfo({
          lobbyId: connection.lobbyId,
          playerId: connection.playerId,
          userName: userName?.trim() || null,
          isGuest: connection.isGuest,
          inviteCode,
          serverBaseUrl: connection.serverBaseUrl,
        });

        await connectHub(connection.serverBaseUrl, connection.lobbyId);
      } catch (e) {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
        useSyncroStore.getState().setConnectionStatus("error");
        if (opts?.throwOnError) throw e;
      }
    },
    [connectHub, directoryClient, tokenLeaseRef],
  );

  const joinByInviteCode = useCallback(
    async (
      inviteCode: string,
      userName?: string,
      opts?: { throwOnError?: boolean },
    ) => {
      try {
        useSyncroStore.getState().setLastError(null);
        const result = await directoryClient.getServer({
          inviteCode,
          userName,
        });
        const { connection } = result;
        const expiresAtMs = Date.parse(connection.expiresUtc);
        tokenLeaseRef.current = {
          token: connection.connectionToken,
          expiresAtMs: Number.isNaN(expiresAtMs)
            ? Date.now() + 60_000
            : expiresAtMs,
        };

        useSyncroStore.getState().setLobbyInfo({
          lobbyId: connection.lobbyId,
          playerId: connection.playerId,
          userName: userName?.trim() || null,
          isGuest: connection.isGuest,
          inviteCode: result.inviteCode ?? inviteCode.trim().toUpperCase(),
          serverBaseUrl: connection.serverBaseUrl,
        });

        await connectHub(connection.serverBaseUrl, connection.lobbyId);
      } catch (e) {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
        useSyncroStore.getState().setConnectionStatus("error");
        if (opts?.throwOnError) throw e;
      }
    },
    [connectHub, directoryClient, tokenLeaseRef],
  );

  const reconnectLobby = useCallback(async (opts?: { silentOnNotFound?: boolean }) => {
    const st = useSyncroStore.getState();
    if (!st.lobbyId || st.connectionStatus === "connected" || st.connectionStatus === "connecting") {
      return;
    }

    try {
      st.setLastError(null);
      st.setConnectionStatus("connecting");
      const refreshed = await directoryClient.getServer({
        lobbyId: st.lobbyId,
        userName: st.userName ?? undefined,
      });

      const expiresAtMs = Date.parse(refreshed.connection.expiresUtc);
      tokenLeaseRef.current = {
        token: refreshed.connection.connectionToken,
        expiresAtMs: Number.isNaN(expiresAtMs)
          ? Date.now() + 60_000
          : expiresAtMs,
      };

      useSyncroStore.getState().setLobbyInfo({
        lobbyId: refreshed.connection.lobbyId,
        playerId: refreshed.connection.playerId,
        isGuest: refreshed.connection.isGuest,
        inviteCode: refreshed.inviteCode ?? st.inviteCode,
        serverBaseUrl: refreshed.connection.serverBaseUrl,
      });

      await connectHub(
        refreshed.connection.serverBaseUrl,
        refreshed.connection.lobbyId,
      );
    } catch (e) {
      if (
        e instanceof SyncroDirectoryError &&
        (e.status === 403 || e.status === 404)
      ) {
        tokenLeaseRef.current = null;
        const preserveError = e.status === 404 && opts?.silentOnNotFound ? null : e.message;
        useSyncroStore.getState().reset(preserveError);
      } else {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
        useSyncroStore.getState().setConnectionStatus("error");
      }
    }
  }, [connectHub, directoryClient, tokenLeaseRef]);

  // Automatically resume a persisted localStorage lobby session after browser refresh (F5)
  useEffect(() => {
    const st = useSyncroStore.getState();
    if (
      st.lobbyId &&
      !hubClientRef.current &&
      st.connectionStatus === "disconnected" &&
      !autoResumeInFlight
    ) {
      autoResumeInFlight = reconnectLobby({ silentOnNotFound: true }).finally(() => {
        autoResumeInFlight = null;
      });
    }
  }, [hubClientRef, reconnectLobby, store.lobbyId]);

  const leaveLobby = useCallback(async () => {
    const { lobbyId } = useSyncroStore.getState();
    const hub = hubClientRef.current;
    hubClientRef.current = null;
    tokenLeaseRef.current = null;

    try {
      if (lobbyId && hub) {
        await hub.leaveLobby(lobbyId).catch(() => {});
        await hub.disconnect().catch(() => {});
      }
    } finally {
      useSyncroStore.getState().reset();
    }
  }, [hubClientRef, tokenLeaseRef]);

  const startGame = useCallback(
    async (gameType: string, config?: string) => {
      const { lobbyId } = useSyncroStore.getState();
      if (!lobbyId || !hubClientRef.current) return;
      try {
        useSyncroStore.getState().setLastError(null);
        useSyncroStore.getState().clearFinishedResult();
        const result = await hubClientRef.current.startGame(
          lobbyId,
          gameType,
          config,
        );
        if (!result.success) {
          useSyncroStore
            .getState()
            .setLastError(result.message ?? result.reasonCode);
        }
      } catch (e) {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
      }
    },
    [hubClientRef],
  );

  const abortGame = useCallback(
    async (gameId?: string) => {
      const { lobbyId, activeGame } = useSyncroStore.getState();
      const targetGameId = gameId ?? activeGame?.gameId;
      if (!lobbyId || !targetGameId || !hubClientRef.current) return;
      try {
        const result = await hubClientRef.current.abortGame(
          lobbyId,
          targetGameId,
        );
        if (!result.success) {
          useSyncroStore
            .getState()
            .setLastError(result.message ?? result.reasonCode);
        }
      } catch (e) {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
      }
    },
    [hubClientRef],
  );

  const sendAction = useCallback(
    async (
      actionType: string,
      payload?: string,
      expectedRevision?: number,
    ): Promise<ActionAck | null> => {
      const { lobbyId, activeGame } = useSyncroStore.getState();
      if (!lobbyId || !activeGame || !hubClientRef.current) return null;
      try {
        const result = await hubClientRef.current.sendAction(
          lobbyId,
          activeGame.gameId,
          actionType,
          payload,
          expectedRevision,
        );
        if (!result.accepted) {
          useSyncroStore
            .getState()
            .setLastError(result.message ?? result.errorCode ?? result.reasonCode);
        } else {
          useSyncroStore.getState().setLastError(null);
        }
        return result;
      } catch (e) {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
        return null;
      }
    },
    [hubClientRef],
  );

  const requestFullState = useCallback(
    async (gameId?: string) => {
      const { lobbyId, activeGame } = useSyncroStore.getState();
      const targetGameId = gameId ?? activeGame?.gameId;
      if (!lobbyId || !targetGameId || !hubClientRef.current) return;
      try {
        await parseAndApplyFullState(
          hubClientRef.current,
          lobbyId,
          targetGameId,
          activeGame?.gameType,
        );
      } catch (e) {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
      }
    },
    [hubClientRef, parseAndApplyFullState],
  );

  const getGameEvents = useCallback(
    async (
      gameId: string,
      fromRevision: number = 0,
    ): Promise<GetGameEventsResponse | null> => {
      const { lobbyId } = useSyncroStore.getState();
      if (!lobbyId || !hubClientRef.current) return null;
      try {
        return await hubClientRef.current.fetchGameEvents(
          lobbyId,
          gameId,
          fromRevision,
        );
      } catch (e) {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
        return null;
      }
    },
    [hubClientRef],
  );

  const toggleReady = useCallback(
    async (isReady: boolean) => {
      const { lobbyId } = useSyncroStore.getState();
      if (!lobbyId || !hubClientRef.current) return;
      try {
        const result = await hubClientRef.current.toggleReady(lobbyId, isReady);
        if (!result.success) {
          useSyncroStore
            .getState()
            .setLastError(result.message ?? result.reasonCode);
        }
      } catch (e) {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
      }
    },
    [hubClientRef],
  );

  const kickPlayer = useCallback(
    async (targetPlayerId: string) => {
      const { lobbyId } = useSyncroStore.getState();
      if (!lobbyId || !hubClientRef.current) return;
      try {
        const result = await hubClientRef.current.kickPlayer(
          lobbyId,
          targetPlayerId,
        );
        if (!result.success) {
          useSyncroStore
            .getState()
            .setLastError(result.message ?? result.reasonCode);
        }
      } catch (e) {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
      }
    },
    [hubClientRef],
  );

  const transferOwnership = useCallback(
    async (targetPlayerId: string) => {
      const { lobbyId } = useSyncroStore.getState();
      if (!lobbyId || !hubClientRef.current) return;
      try {
        const result = await hubClientRef.current.transferOwnership(
          lobbyId,
          targetPlayerId,
        );
        if (!result.success) {
          useSyncroStore
            .getState()
            .setLastError(result.message ?? result.reasonCode);
        }
      } catch (e) {
        useSyncroStore
          .getState()
          .setLastError(e instanceof Error ? e.message : String(e));
      }
    },
    [hubClientRef],
  );

  const clearFinishedResult = useCallback(() => {
    useSyncroStore.getState().clearFinishedResult();
  }, []);

  const clearError = useCallback(() => {
    useSyncroStore.getState().setLastError(null);
  }, []);

  return {
    connectionStatus: store.connectionStatus,
    lobbyId: store.lobbyId,
    playerId: store.playerId,
    userName: store.userName,
    isGuest: store.isGuest,
    inviteCode: store.inviteCode,
    players: store.players,
    activeGame: store.activeGame,
    games: store.games,
    publicState: store.publicState,
    privateState: store.privateState,
    lastFinishedGameId: store.lastFinishedGameId,
    lastFinishedPublicState: store.lastFinishedPublicState,
    recentEvents: store.recentEvents,
    lastError: store.lastError,
    createLobby,
    joinByInviteCode,
    leaveLobby,
    startGame,
    abortGame,
    sendAction,
    requestFullState,
    getGameEvents,
    transferOwnership,
    toggleReady,
    kickPlayer,
    reconnectLobby,
    clearFinishedResult,
    clearError,
  };
}

/**
 * Strongly-typed game hook returning validated publicState, privateState, and lastFinishedPublicState
 * inferred directly from a `defineGame(...)` handle without manual casts or duplicate Zod schemas.
 */
export function useSyncroGame<TPublic, TPrivate = unknown>(
  game: TypedGameHandle<TPublic, TPrivate>,
) {
  const syncro = useSyncro();
  const isCurrentGame =
    !syncro.activeGame || syncro.activeGame.gameType === game.gameType;

  return {
    ...syncro,
    publicState: (isCurrentGame ? syncro.publicState : null) as TPublic | null,
    privateState: (isCurrentGame ? syncro.privateState : null) as TPrivate | null,
    lastFinishedPublicState: syncro.lastFinishedPublicState as TPublic | null,
  };
}
