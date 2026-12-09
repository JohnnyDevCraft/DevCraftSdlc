// electron-builder entry point for the dist* scripts (WI-138, Planning decision D1). It extends electron-builder.yml
// and sets the app version from Directory.Build.props when electron-builder loads it, so the installers, the app
// metadata and the artifact names all carry the product version. This file holds no version and nothing writes it.
// It is not in electron-builder.yml `files:`, so the packaged app never needs props at run time.
import { defaultPropsPath, readProductVersion } from './scripts/product-version.mjs';

export default async () => ({
  extends: './electron-builder.yml',
  extraMetadata: { version: readProductVersion(defaultPropsPath()) },
});
