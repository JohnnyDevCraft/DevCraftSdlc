import { Provider } from '@angular/core';
import { ApiService } from '../core/api.service';
import { AssistLaunchRequest } from '../core/models';

/**
 * A stub ApiService for specs that open the AI Assistance modal (WI-150 Analysis AN-2). The modal's constructor calls
 * agentSystems() and settings(); both resolve small fixtures here, so no test makes a network call. assistLaunch()
 * only records its requests, so a test can assert that nothing was launched.
 */
export class AssistApiStub {
  readonly launches: AssistLaunchRequest[] = [];

  agentSystems() {
    return Promise.resolve([
      {
        id: 's1',
        name: 'Claude',
        executable: 'claude',
        arguments: '',
        interactiveArguments: '',
        modelArg: '',
        thinkingLevelArg: '',
        version: null,
        active: true,
        models: [{ id: 'm1', name: 'Opus', value: 'opus', active: true }],
        thinkingLevels: [],
      },
    ]);
  }

  settings() {
    return Promise.resolve({ builtInAgents: { system: 'Claude', model: 'opus', thinkingLevel: '' } });
  }

  assistLaunch(request: AssistLaunchRequest) {
    this.launches.push(request);
    return Promise.resolve({ launched: true });
  }
}

/** Provides one AssistApiStub as the ApiService. */
export function provideAssistApiStub(stub = new AssistApiStub()): Provider[] {
  return [
    { provide: AssistApiStub, useValue: stub },
    { provide: ApiService, useValue: stub },
  ];
}
