import * as signalR from "@microsoft/signalr";
import type { z } from "zod";
import {
  CommandResult,
  CommandResultSchema,
  ActionAck,
  ActionAckSchema,
  PublicStateUpdated,
  PublicStateUpdatedSchema,
  PrivateStateUpdated,
  PrivateStateUpdatedSchema,
  PublicStatePending,
  PublicStatePendingSchema,
  GameInProgress,
  GameInProgressSchema,
  LobbyPlayersUpdated,
  LobbyPlayersUpdatedSchema,
  LobbyGamesUpdated,
  LobbyGamesUpdatedSchema,
  PlayerLeft,
  PlayerLeftSchema,
  PlayerKicked,
  PlayerKickedSchema,
  GameAborted,
  GameAbortedSchema,
  GameFinished,
  GameFinishedSchema,
  GameEventsEmitted,
  GameEventsEmittedSchema,
  FullStateResponse,
  FullStateResponseSchema,
  GetGameEventsResponse,
  GetGameEventsResponseSchema,
  LobbyGamesSnapshot,
  LobbyGamesSnapshotSchema,
} from "./schemas.js";

export interface SyncroHubClientOptions {
  baseUrl: string;
  hubPath?: string;
  getToken: () => Promise<string>;
  onPublicStateUpdated?: (event: PublicStateUpdated) => void;
  onPrivateStateUpdated?: (event: PrivateStateUpdated) => void;
  onPublicStatePending?: (event: PublicStatePending) => void;
  onGameInProgress?: (event: GameInProgress) => void;
  onLobbyPlayersUpdated?: (event: LobbyPlayersUpdated) => void;
  onLobbyGamesUpdated?: (event: LobbyGamesUpdated) => void;
  onPlayerLeft?: (event: PlayerLeft) => void;
  onPlayerKicked?: (event: PlayerKicked) => void;
  onGameAborted?: (event: GameAborted) => void;
  onGameFinished?: (event: GameFinished) => void;
  onGameEventsEmitted?: (event: GameEventsEmitted) => void;
  onProtocolError?: (eventName: string, error: unknown) => void;
}

export class SyncroHubClient {
  private connection: signalR.HubConnection;
  private intentionalStop = false;

  constructor(private readonly options: SyncroHubClientOptions) {
    this.connection = this.buildConnection();
  }

  get wasStoppedIntentionally(): boolean {
    return this.intentionalStop;
  }

  private subscribeEvent<T>(
    conn: signalR.HubConnection,
    eventName: string,
    schema: z.ZodType<T, z.ZodTypeDef, unknown>,
    handler?: (event: T) => void,
  ) {
    conn.on(eventName, (data: unknown) => {
      const parsed = schema.safeParse(data);
      if (parsed.success) {
        handler?.(parsed.data);
      } else {
        this.options.onProtocolError?.(eventName, parsed.error);
      }
    });
  }

  private buildConnection(): signalR.HubConnection {
    const cleanBase = this.options.baseUrl.replace(/\/+$/, "");
    const hubPath = this.options.hubPath ?? "/syncro";

    const conn = new signalR.HubConnectionBuilder()
      .withUrl(`${cleanBase}${hubPath}`, {
        accessTokenFactory: () => this.options.getToken(),
      })
      .withAutomaticReconnect()
      .build();

    this.subscribeEvent(conn, "PublicStateUpdated", PublicStateUpdatedSchema, this.options.onPublicStateUpdated);
    this.subscribeEvent(conn, "PrivateStateUpdated", PrivateStateUpdatedSchema, this.options.onPrivateStateUpdated);
    this.subscribeEvent(conn, "PublicStatePending", PublicStatePendingSchema, this.options.onPublicStatePending);
    this.subscribeEvent(conn, "GameInProgress", GameInProgressSchema, this.options.onGameInProgress);
    this.subscribeEvent(conn, "LobbyPlayersUpdated", LobbyPlayersUpdatedSchema, this.options.onLobbyPlayersUpdated);
    this.subscribeEvent(conn, "LobbyGamesUpdated", LobbyGamesUpdatedSchema, this.options.onLobbyGamesUpdated);
    this.subscribeEvent(conn, "PlayerLeft", PlayerLeftSchema, this.options.onPlayerLeft);
    this.subscribeEvent(conn, "PlayerKicked", PlayerKickedSchema, this.options.onPlayerKicked);
    this.subscribeEvent(conn, "GameAborted", GameAbortedSchema, this.options.onGameAborted);
    this.subscribeEvent(conn, "GameFinished", GameFinishedSchema, this.options.onGameFinished);
    this.subscribeEvent(conn, "GameEventsEmitted", GameEventsEmittedSchema, this.options.onGameEventsEmitted);

    return conn;
  }

  async connect(): Promise<void> {
    this.intentionalStop = false;
    await this.connection.start();
  }

  async disconnect(): Promise<void> {
    this.intentionalStop = true;
    await this.connection.stop();
  }

  async joinLobby(lobbyId: string): Promise<CommandResult> {
    const result = await this.connection.invoke("JoinLobby", { lobbyId });
    return CommandResultSchema.parse(result);
  }

  async leaveLobby(lobbyId: string): Promise<CommandResult> {
    const result = await this.connection.invoke("LeaveLobby", { lobbyId });
    return CommandResultSchema.parse(result);
  }

  async toggleReady(lobbyId: string, isReady: boolean): Promise<CommandResult> {
    const result = await this.connection.invoke("ToggleReady", lobbyId, isReady);
    return CommandResultSchema.parse(result);
  }

  async kickPlayer(
    lobbyId: string,
    targetPlayerId: string,
  ): Promise<CommandResult> {
    const result = await this.connection.invoke("KickPlayer", lobbyId, targetPlayerId);
    return CommandResultSchema.parse(result);
  }

  async transferOwnership(
    lobbyId: string,
    targetPlayerId: string,
  ): Promise<CommandResult> {
    const result = await this.connection.invoke(
      "TransferOwnership",
      lobbyId,
      targetPlayerId,
    );
    return CommandResultSchema.parse(result);
  }

  async startGame(
    lobbyId: string,
    gameType: string,
    config?: string,
  ): Promise<CommandResult> {
    const result = await this.connection.invoke("StartGame", {
      lobbyId,
      gameType,
      config: config ?? null,
    });
    return CommandResultSchema.parse(result);
  }

  async abortGame(lobbyId: string, gameId: string): Promise<CommandResult> {
    const result = await this.connection.invoke("AbortGame", lobbyId, gameId);
    return CommandResultSchema.parse(result);
  }

  async getLobbyGamesSnapshot(lobbyId: string): Promise<CommandResult> {
    const result = await this.connection.invoke("GetLobbyGamesSnapshot", lobbyId);
    return CommandResultSchema.parse(result);
  }

  async fetchLobbyGamesSnapshot(lobbyId: string): Promise<LobbyGamesSnapshot | null> {
    const cmd = await this.getLobbyGamesSnapshot(lobbyId);
    if (!cmd.success || cmd.payload == null) return null;
    return LobbyGamesSnapshotSchema.parse(cmd.payload);
  }

  async requestFullState(
    lobbyId: string,
    gameId: string,
  ): Promise<CommandResult> {
    const result = await this.connection.invoke("RequestFullState", {
      lobbyId,
      gameId,
    });
    return CommandResultSchema.parse(result);
  }

  async fetchFullState(
    lobbyId: string,
    gameId: string,
  ): Promise<FullStateResponse | null> {
    const cmd = await this.requestFullState(lobbyId, gameId);
    if (!cmd.success || cmd.payload == null) return null;
    return FullStateResponseSchema.parse(cmd.payload);
  }

  async getGameEvents(
    lobbyId: string,
    gameId: string,
    fromRevision: number = 0,
  ): Promise<CommandResult> {
    const result = await this.connection.invoke("GetGameEvents", {
      lobbyId,
      gameId,
      fromRevision,
    });
    return CommandResultSchema.parse(result);
  }

  async fetchGameEvents(
    lobbyId: string,
    gameId: string,
    fromRevision: number = 0,
  ): Promise<GetGameEventsResponse | null> {
    const cmd = await this.getGameEvents(lobbyId, gameId, fromRevision);
    if (!cmd.success || cmd.payload == null) return null;
    return GetGameEventsResponseSchema.parse(cmd.payload);
  }

  async sendAction(
    lobbyId: string,
    gameId: string,
    actionType: string,
    payload?: string,
    expectedRevision?: number,
  ): Promise<ActionAck> {
    const result = await this.connection.invoke("SendAction", {
      lobbyId,
      gameId,
      actionType,
      payload: payload ?? null,
      expectedRevision: expectedRevision ?? null,
    });
    return ActionAckSchema.parse(result);
  }

  get state(): signalR.HubConnectionState {
    return this.connection.state;
  }

  onReconnecting(cb: (error?: Error) => void): void {
    this.connection.onreconnecting(cb);
  }

  onReconnected(cb: (connectionId?: string) => void): void {
    this.connection.onreconnected(cb);
  }

  onClose(cb: (error?: Error) => void): void {
    this.connection.onclose(cb);
  }
}
