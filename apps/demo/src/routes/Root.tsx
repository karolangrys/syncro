import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { SyncroProvider } from '@syncro/react';
import { Outlet } from '@tanstack/react-router';
import { registry } from '../registry';

const queryClient = new QueryClient();
const directoryBaseUrl =
  import.meta.env.VITE_SYNCRO_DIRECTORY_BASE_URL || 'http://localhost:5000';

export function RootLayout() {
  return (
    <QueryClientProvider client={queryClient}>
      <SyncroProvider registry={registry} directoryBaseUrl={directoryBaseUrl}>
        <div className="min-h-screen bg-gray-100 p-8">
          <Outlet />
        </div>
      </SyncroProvider>
    </QueryClientProvider>
  );
}
