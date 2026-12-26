import { zodResolver } from "@hookform/resolvers/zod";
import { createApiClient } from "@starlights/api-client";
import { Button } from "@starlights/ui-framework/button";
import { Card, CardContent, CardHeader, CardTitle } from "@starlights/ui-framework/card";
import { Field, FieldError, FieldGroup, FieldLabel } from "@starlights/ui-framework/field";
import { Input } from "@starlights/ui-framework/input";
import { ThemeProvider, useTheme } from "@starlights/ui-framework/theme-provider";
import { QueryClient, QueryClientProvider, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { StrictMode, useState } from "react";
import { createRoot } from "react-dom/client";
import { useForm } from "react-hook-form";
import { BrowserRouter, Link, Navigate, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import { z } from "zod";
import { accountError, normalizeFailure, recoveryPath } from "./api-errors.mjs";
import { readLinkAndScrub, safeReturn } from "./navigation.mjs";
import "./index.css";

const api = createApiClient();
const link = readLinkAndScrub(window.location, window.history);
const privacy = "If this address can be used, you'll receive an email.";
const schema = z.record(z.string(), z.string());
type Values = Record<string, string>;
type FieldName = "username" | "email" | "password" | "currentPassword" | "newPassword" | "newEmail";
type Kind = "sign-in" | "register" | "resend-confirmation" | "confirm-email" | "forgot-password"
  | "reset-password" | "change-password" | "change-email" | "confirm-email-change";
type Failure = ReturnType<typeof accountError>;

const pages: Record<Kind, { title: string; fields: FieldName[]; action: string }> = {
  "sign-in": { title: "Sign in", fields: ["username", "password"], action: "Sign in" },
  register: { title: "Create an account", fields: ["username", "email", "password"], action: "Register" },
  "resend-confirmation": { title: "Resend confirmation", fields: ["email"], action: "Send confirmation" },
  "confirm-email": { title: "Confirm your email", fields: ["password"], action: "Confirm email" },
  "forgot-password": { title: "Forgot password", fields: ["email"], action: "Send reset link" },
  "reset-password": { title: "Reset password", fields: ["newPassword"], action: "Reset password" },
  "change-password": { title: "Change password", fields: ["currentPassword", "newPassword"], action: "Change password" },
  "change-email": { title: "Add or change email", fields: ["newEmail", "password"], action: "Send confirmation" },
  "confirm-email-change": { title: "Confirm your new email", fields: [], action: "Confirm email change" },
};

const labels: Record<FieldName, string> = {
  username: "Username or email", email: "Email address", password: "Password",
  currentPassword: "Current password", newPassword: "New password", newEmail: "New email address",
};

async function submit(kind: Kind, values: Values) {
  const { username = "", email = "", password = "", currentPassword = "", newPassword = "", newEmail = "" } = values;
  const tokenData = { userId: link.userId, token: link.token };
  const result = await (async () => {
    switch (kind) {
      case "sign-in": return api.POST("/api/identity/sign-in", { body: { username, password } });
      case "register": return api.POST("/api/identity/register", { body: { username, email, password } });
      case "resend-confirmation": return api.POST("/api/identity/resend-confirmation", { body: { email } });
      case "forgot-password": return api.POST("/api/identity/forgot-password", { body: { email } });
      case "confirm-email": return api.POST("/api/identity/confirm-email", { body: { ...tokenData, password } });
      case "reset-password": return api.POST("/api/identity/reset-password", { body: { ...tokenData, newPassword } });
      case "change-password": return api.POST("/api/identity/change-password", { body: { currentPassword, newPassword } });
      case "change-email": return api.POST("/api/identity/change-email", { body: { newEmail, password } });
      case "confirm-email-change": return api.POST("/api/identity/confirm-email-change", { body: { ...tokenData, newEmail: link.email } });
    }
  })();
  if (!result.response.ok) throw accountError(result.response.status, result.error);
}

function ThemeToggle() {
  const { theme, setTheme } = useTheme();
  return <Button variant="outline" type="button" onClick={() => setTheme(theme === "dark" ? "light" : "dark")}>
    {theme === "dark" ? "Light theme" : "Dark theme"}
  </Button>;
}

function Shell() {
  return <div className="min-h-screen bg-background text-foreground">
    <header className="mx-auto flex max-w-xl items-center justify-between p-4">
      <a href="/" className="font-semibold underline-offset-4 hover:underline">Starlights</a>
      <ThemeToggle />
    </header>
    <main className="mx-auto max-w-xl p-4">
      <Routes>
        <Route index element={<Navigate to="sign-in" replace />} />
        {Object.keys(pages).map((kind) => <Route key={kind} path={kind} element={<AccountForm key={kind} kind={kind as Kind} />} />)}
        <Route path="settings" element={<Settings />} />
        <Route path="*" element={<p>Page not found. <Link to="/sign-in">Sign in</Link></p>} />
      </Routes>
    </main>
  </div>;
}

function AccountForm({ kind }: { kind: Kind }) {
  const page = pages[kind];
  const navigate = useNavigate();
  const location = useLocation();
  const [notice, setNotice] = useState("");
  const form = useForm<Values>({ resolver: zodResolver(schema), defaultValues: Object.fromEntries(page.fields.map(field => [field, ""])) });
  const mutation = useMutation<void, Failure, Values>({
    mutationFn: async (values) => {
      try {
        await submit(kind, values);
      } catch (error) {
        throw normalizeFailure(error);
      }
    },
    onSuccess: () => {
      form.reset();
      if (kind === "sign-in") {
        window.location.assign(safeReturn(new URLSearchParams(location.search).get("returnTo"), window.location.origin));
      } else if (kind === "reset-password" || kind === "confirm-email-change") {
        navigate("/sign-in", { replace: true, state: { notice: "Completed. Please sign in." } });
      } else if (kind === "confirm-email") {
        navigate("/sign-in", { replace: true, state: { notice: "Email confirmed. Please sign in." } });
      } else {
        setNotice(["register", "resend-confirmation", "forgot-password"].includes(kind) ? privacy
          : kind === "change-email" ? "If this address can be used, you'll receive an email."
            : "Password changed. Your current session remains signed in.");
      }
    },
  });
  const badLink = ["confirm-email", "reset-password", "confirm-email-change"].includes(kind)
    && (!link.userId || !link.token || (kind === "confirm-email-change" && !link.email));
  const tokenError = badLink || Boolean(mutation.error?.fields.token);
  return <Card>
    <CardHeader><CardTitle><h1>{page.title}</h1></CardTitle></CardHeader>
    <CardContent>
      <form onSubmit={form.handleSubmit(values => mutation.mutate(values))} noValidate>
        <FieldGroup>
          {page.fields.map(field => {
            const error = mutation.error?.fields[field.toLowerCase()]?.join(" ");
            const isPassword = field.toLowerCase().includes("password");
            const label = kind === "register" && field === "username" ? "Username" : labels[field];
            return <Field key={field} data-invalid={Boolean(error)}>
              <FieldLabel htmlFor={field}>{label}</FieldLabel>
              <Input id={field} type={isPassword ? "password" : field.toLowerCase().includes("email") ? "email" : "text"}
                autoComplete={isPassword ? (field === "newPassword" || kind === "register" || kind === "reset-password" ? "new-password" : "current-password") : field.toLowerCase().includes("email") ? "email" : "username"}
                required aria-invalid={Boolean(error)} aria-describedby={`${field}-error`} {...form.register(field, { required: true })} />
              <FieldError id={`${field}-error`}>{error}</FieldError>
            </Field>;
          })}
          {notice && <p role="status">{notice}</p>}
          {location.state?.notice && <p role="status">{String(location.state.notice)}</p>}
          {mutation.isError && <p role="alert">{mutation.error?.message ?? "Unable to complete the request. Try again."}</p>}
          {kind === "register" && mutation.error?.message === "This operation is not available." && <p>Registration is currently unavailable.</p>}
          {mutation.error?.unconfirmed && <p><Link className="underline" to="/resend-confirmation">Resend confirmation</Link></p>}
          {tokenError && <p role="alert">This link is invalid or expired. <Link className="underline" to={recoveryPath(kind)}>Request a new link</Link>.</p>}
          <Button type="submit" disabled={mutation.isPending || badLink}>{page.action}</Button>
          <nav className="flex flex-wrap gap-4 text-sm">
            <Link className="underline" to="/sign-in">Sign in</Link>
            <Link className="underline" to="/register">Register</Link>
            <Link className="underline" to="/forgot-password">Forgot password?</Link>
            <Link className="underline" to="/settings">Account settings</Link>
          </nav>
        </FieldGroup>
      </form>
    </CardContent>
  </Card>;
}

function Settings() {
  const client = useQueryClient();
  const session = useQuery({
    queryKey: ["session"],
    queryFn: async () => {
      const { data, response } = await api.GET("/api/identity/session");
      if (response.status === 401) return null;
      if (!response.ok) throw new Error("Unable to load session.");
      return data;
    },
    retry: false,
  });
  const signOut = useMutation({
    mutationFn: async () => {
      const { response } = await api.POST("/api/identity/sign-out");
      if (!response.ok && response.status !== 401) throw new Error("Unable to sign out.");
    },
    onSuccess: () => { void client.invalidateQueries({ queryKey: ["session"] }); },
  });
  if (session.isPending) return <p role="status">Checking your session...</p>;
  if (session.isError) return <p role="alert">Unable to check your session. Try again later.</p>;
  if (!session.data) return <Navigate to="/sign-in" replace />;
  return <Card><CardHeader><CardTitle><h1>Account settings</h1></CardTitle></CardHeader>
    <CardContent className="space-y-4">
      <p>Signed in as {session.data.username}</p>
      <p><Link className="underline" to="/change-password">Change password</Link></p>
      <p><Link className="underline" to="/change-email">Add or change email</Link></p>
      <Button onClick={() => signOut.mutate()} disabled={signOut.isPending}>Sign out</Button>
      {signOut.isError && <p role="alert">Unable to sign out. Try again.</p>}
    </CardContent>
  </Card>;
}

createRoot(document.getElementById("root")!).render(
  <StrictMode><QueryClientProvider client={new QueryClient()}>
    <ThemeProvider defaultTheme="dark" storageKey="starlights-ui-theme">
      <BrowserRouter basename="/account"><Shell /></BrowserRouter>
    </ThemeProvider>
  </QueryClientProvider></StrictMode>,
);
