// Read from package.json at build time; esbuild inlines only the named field.
import { version } from '../../package.json';

export const APP_VERSION: string = version;
