import { RootRoute, Route } from '@tanstack/react-router';
import { RootLayout } from './Root';
import { HomePage } from './home/HomePage';
import { LobbyPage } from './lobby/LobbyPage';

const rootRoute = new RootRoute({
  component: RootLayout,
});

const homeRoute = new Route({
  getParentRoute: () => rootRoute,
  path: '/',
  component: HomePage,
});

const lobbyRoute = new Route({
  getParentRoute: () => rootRoute,
  path: '/lobby',
  component: LobbyPage,
});

export const routeTree = rootRoute.addChildren([homeRoute, lobbyRoute]);
