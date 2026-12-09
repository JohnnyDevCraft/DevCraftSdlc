// The product version from Directory.Build.props. scripts/product-version.mjs generates version.generated.ts
// (git-ignored) before every npm build, serve, test, start and dist script, and esbuild bundles it.
export { PRODUCT_VERSION as APP_VERSION } from './version.generated';
