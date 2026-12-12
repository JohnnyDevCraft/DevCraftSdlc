import { TestBed } from '@angular/core/testing';
import { AgentListComponent } from './agent-list.component';
import { ApiService } from '../../core/api.service';
import { DialogService } from '../../core/dialog.service';
import { AgentListEntry, AgentRole, AgentSystem } from '../../core/models';

const system = { id: 's1', name: 'Claude', active: true, models: [{ id: 'm1', name: 'opus', value: 'opus', active: true }], thinkingLevels: [] } as unknown as AgentSystem;

const entry = (role: AgentRole | null): AgentListEntry =>
  ({
    agent: { id: 'a1', name: 'Builder', systemId: 's1', system: 'Claude', modelId: 'm1', model: 'opus', thinkingLevelId: null, thinkingLevel: null, personaPrompt: '', projectId: null, project: null, status: 'Approval', gated: false, active: null, role },
    links: { skillIds: [], governanceIds: [] },
  }) as AgentListEntry;

async function render(role: AgentRole | null) {
  const api = { agents: vi.fn().mockResolvedValue([entry(role)]), saveAgent: vi.fn().mockResolvedValue({}) };
  await TestBed.configureTestingModule({
    imports: [AgentListComponent],
    providers: [{ provide: ApiService, useValue: api }, { provide: DialogService, useValue: { error: vi.fn(), confirm: vi.fn() } }],
  }).compileComponents();
  const f = TestBed.createComponent(AgentListComponent);
  for (const [key, value] of Object.entries({ kind: 'agents', title: 'Step agents', systems: [system], projects: [], skills: [], governance: [] })) {
    f.componentRef.setInput(key, value);
  }
  await f.whenStable();
  f.detectChanges();
  const root = f.nativeElement as HTMLElement;
  const press = async (text: string) => {
    [...root.querySelectorAll('button')].find((b) => b.textContent!.trim() === text)!.click();
    await f.whenStable();
    f.detectChanges();
  };
  return { root, api, press };
}

// TEST-503 (WI-145 R32)
describe('AgentListComponent roles', () => {
  it('shows a Build & Test agent by its role and edits it without a status or gate', async () => {
    const { root, api, press } = await render('BuildTest');
    expect(root.querySelector('tbody .badge')!.textContent).toBe('Build & Test');

    await press('Edit');
    expect(root.querySelector('[name=role]')).not.toBeNull();
    expect(root.querySelector('[name=status]')).toBeNull();
    expect(root.querySelector('[name=gated]')).toBeNull();

    await press('Save');
    expect(api.saveAgent.mock.calls[0][2]).toMatchObject({ role: 'BuildTest', gated: false });
  });

  it('treats an agent without a role as a step agent', async () => {
    const { root, api, press } = await render(null);
    expect(root.querySelector('tbody .badge')!.textContent).toBe('Approval');

    await press('Edit');
    expect(root.querySelector('[name=status]')).not.toBeNull();

    await press('Save');
    expect(api.saveAgent.mock.calls[0][2]).toMatchObject({ role: 'Step', status: 'Approval' });
  });
});
