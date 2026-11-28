export const enTranslations = {
  createLobby: {
    title: "Create Lobby",
    playerNamePlaceholder: "Your name (optional)",
    button: "Create",
  },
  joinLobby: {
    title: "Join Lobby",
    inviteCodePlaceholder: "Invite code",
    button: "Join",
  },
  connectionStatus: {
    disconnected: "Disconnected",
    connecting: "Connecting...",
    connected: "Connected",
    reconnecting: "Reconnecting...",
    error: "Error",
  },
  lobbyView: {
    title: "Lobby",
    copyInviteCode: "Copy invite code",
    copied: "Copied!",
    playersHeading: "Players",
    youSuffix: "(you)",
    hostBadge: "Host",
    readyBadge: "Ready",
    notReadyBadge: "Not ready",
    kickPlayer: "Kick player",
    makeHost: "Make host",
    gameHeading: "Game",
    selectGamePlaceholder: "Select game",
    markReady: "Ready up",
    markUnready: "Unready",
    startGame: "Start Game",
    leaveLobby: "Leave Lobby",
    abortGame: "Abort Game",
  },
  leaderboard: {
    rank: "#",
    player: "Player",
    score: "Score",
    avgTime: "Avg Time",
  },
  gameDebug: {
    title: "Debug",
    lobbyId: "Lobby ID",
    gameId: "Game ID",
    revision: "Revision",
    gameType: "Game Type",
    lastError: "Last Error",
  },
} as const;

export type SyncroTranslations = {
  [K in keyof typeof enTranslations]: {
    [P in keyof (typeof enTranslations)[K]]: string;
  };
};
