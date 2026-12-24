import { Toaster } from "@starlights/ui-framework/sonner";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { RouterProvider, createBrowserRouter } from "react-router-dom";
import { ThemeProvider } from "@starlights/ui-framework/theme-provider";
import "./index.css";
import AboutPage from "./pages/about/Index.tsx";
import { LandingPage2 } from "./pages/landing/Index.tsx";
// import "./styles/typography.css";
import App from "./App.tsx";
import { characterRoutes } from "./features/characters/character-routes";
import { DevelopmentPage } from "./pages/development/Index.tsx";
import { LibraryDevelopmentPage } from "./pages/development/library-page.tsx";
import BuilderAppLayout2 from "./pages/layouts/builder-app-layout-2.tsx";
import BuilderAppLayout from "./pages/layouts/builder-app-layout.tsx";
import { AuthGate } from "./features/identity/auth-gate.tsx";

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: 1,
      staleTime: 5_000,
      refetchOnWindowFocus: false,
    },
  },
});

const router = createBrowserRouter([{ element: <AuthGate />, hydrateFallbackElement: <main className="container mx-auto p-8" role="status">Loading Starlights...</main>, children: [
  {
    path: "/app",
    element: <BuilderAppLayout />,
    index: true,
  },
  {
    path: "/app2",
    element: <BuilderAppLayout2 />,
    index: true,
  },
  {
    path: "/",
    element: <App />,
    children: [
      { index: true, element: <LandingPage2 /> },
      { path: "about", element: <AboutPage /> },
      { path: "files", lazy: async () => ({ Component: (await import("./features/file-management/private-files-page")).PrivateFilesPage }) },
      { path: "development", element: <DevelopmentPage /> },
      { path: "lib", element: <LibraryDevelopmentPage /> },
    ],
  },
  ...characterRoutes,
]}], { basename: "/builder" });

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <ThemeProvider defaultTheme="dark" storageKey="starlights-ui-theme">
        <RouterProvider router={router} />
        {/* <ReactQueryDevtools initialIsOpen={false} buttonPosition="bottom-left" /> */}
        <Toaster />
      </ThemeProvider>
    </QueryClientProvider>
  </StrictMode>,
);
