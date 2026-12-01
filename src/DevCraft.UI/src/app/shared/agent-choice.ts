import { AgentSystem, NamedValue } from '../core/models';

/** Active agent systems, for choosing the agent a built-in run (WorkItem Init, import) uses. */
export function activeSystems(systems: AgentSystem[]): AgentSystem[] {
  return systems.filter((s) => s.active);
}

/** A system's active models. */
export function activeModels(system: AgentSystem | null | undefined): NamedValue[] {
  return (system?.models ?? []).filter((m) => m.active);
}

/** A system's active thinking levels. */
export function activeLevels(system: AgentSystem | null | undefined): NamedValue[] {
  return (system?.thinkingLevels ?? []).filter((t) => t.active);
}

/** True for an absolute http or https URL. */
export function isHttpUrl(text: string): boolean {
  try {
    const url = new URL(text.trim());
    return url.protocol === 'http:' || url.protocol === 'https:';
  } catch {
    return false;
  }
}
