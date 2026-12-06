import type { Plugin } from '../runtime/core';
import { noCtrlQ } from './noCtrlQ';
import { projectGroups } from './projectGroups';

export const plugins: Plugin[] = [noCtrlQ, projectGroups];
