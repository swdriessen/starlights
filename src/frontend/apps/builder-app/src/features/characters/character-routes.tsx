import { CharacterBuildEditorRoute } from "./reference-character-page";
import { CharacterWorkspace } from "./character-workspace";
import CharactersLayout from "../../pages/layouts/builder-layout";
import { CharacterDetailsPage } from "../../pages/characters/builder";

export const characterRoutes = [
  {
    path: "/characters",
    element: <CharacterWorkspace />,
    children: [
      { index: true, lazy: async () => ({ Component: (await import("./character-collection-page")).CharacterCollectionPage }) },
      { path: ":id", lazy: async () => ({ Component: (await import("./character-overview-page")).CharacterOverviewPage }) },
      { path: "create", lazy: async () => ({ Component: (await import("./create-character-page")).CreateCharacterPage }) },
    ],
  },
  {
    path: "/characters/:id/builder",
    element: <CharactersLayout />,
    children: [{ index: true, element: <CharacterDetailsPage /> }],
  },
  {
    path: "/characters/:id/build",
    element: <CharacterWorkspace />,
    children: [{ index: true, element: <CharacterBuildEditorRoute /> }],
  },
];
