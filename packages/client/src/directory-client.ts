import {
  CreateLobbyResponseSchema,
  CreateLobbyResponse,
  DirectoryServerResponseSchema,
  DirectoryServerResponse,
} from "./schemas.js";

export class SyncroDirectoryError extends Error {
  constructor(
    message: string,
    public readonly status: number,
    public readonly reasonCode?: string,
  ) {
    super(message);
    this.name = "SyncroDirectoryError";
  }
}

export class SyncroDirectoryClient {
  private readonly normalizedBaseUrl: string;

  constructor(baseUrl: string) {
    this.normalizedBaseUrl = baseUrl.replace(/\/+$/, "");
  }

  async createLobby(userName?: string): Promise<CreateLobbyResponse> {
    const response = await fetch(`${this.normalizedBaseUrl}/api/lobbies`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      credentials: "include",
      body: JSON.stringify({ userName: userName?.trim() || null }),
    });

    if (!response.ok) {
      throw await this.parseError(response, "Failed to create lobby");
    }

    const data = await response.json();
    return CreateLobbyResponseSchema.parse(data);
  }

  async getServer(params: {
    inviteCode?: string;
    lobbyId?: string;
    userName?: string;
  }): Promise<DirectoryServerResponse> {
    const response = await fetch(`${this.normalizedBaseUrl}/api/server`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      credentials: "include",
      body: JSON.stringify({
        lobbyId: params.lobbyId ?? null,
        inviteCode: params.inviteCode?.trim() || null,
        userName: params.userName?.trim() || null,
      }),
    });

    if (!response.ok) {
      throw await this.parseError(response, "Failed to connect to lobby");
    }

    const data = await response.json();
    return DirectoryServerResponseSchema.parse(data);
  }

  private async parseError(
    response: Response,
    fallbackPrefix: string,
  ): Promise<SyncroDirectoryError> {
    let reasonCode: string | undefined;
    let detailMessage: string | undefined;

    try {
      const contentType = response.headers.get("content-type") ?? "";
      if (contentType.includes("application/json")) {
        const json = (await response.json()) as {
          reasonCode?: string;
          message?: string;
          detail?: string;
        };
        reasonCode = json.reasonCode;
        detailMessage = json.message ?? json.detail;
      } else {
        const text = (await response.text()).trim();
        if (text) detailMessage = text.replace(/^"|"$/g, "");
      }
    } catch {
      // Ignore body parse errors
    }

    return new SyncroDirectoryError(
      detailMessage || `${fallbackPrefix} (${response.status})`,
      response.status,
      reasonCode,
    );
  }
}
