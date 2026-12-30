import "@fontsource-variable/geist";
import "@fontsource-variable/geist-mono";
// Fonte da paleta Foundation. O navegador só baixa o arquivo quando a paleta está em uso.
import "@fontsource-variable/rubik";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { configureApiClient } from "@templateapp/api-client";
import { App } from "./app/app";
import "./index.css";

configureApiClient({ baseUrl: import.meta.env.VITE_API_URL ?? "" });

createRoot(document.getElementById("app")!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
