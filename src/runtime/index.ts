import { isClaudePage, onReady, runPlugins } from './core';
import { plugins } from '../plugins';

const w = window as any;
if (!w.__claudeShellLoaded && isClaudePage(location)) {
  w.__claudeShellLoaded = true;
  onReady(() => runPlugins(plugins));
}
