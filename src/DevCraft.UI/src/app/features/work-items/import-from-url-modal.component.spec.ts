import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ImportFromUrlModalComponent } from './import-from-url-modal.component';
import { ApiService } from '../../core/api.service';

const systems = [
  {
    id: 's1',
    name: 'Claude',
    executable: 'claude',
    active: true,
    models: [
      { id: 'm1', name: 'Opus', value: 'opus', active: true },
      { id: 'm2', name: 'Sonnet', value: 'sonnet', active: true },
      { id: 'm0', name: 'Retired', value: 'retired', active: false },
    ],
    thinkingLevels: [{ id: 't1', name: 'High', value: 'high', active: true }],
  },
  {
    id: 's2',
    name: 'Codex',
    executable: 'codex',
    active: true,
    models: [{ id: 'm3', name: 'GPT', value: 'gpt', active: true }],
    thinkingLevels: [],
  },
  { id: 's3', name: 'Old', executable: 'old', active: false, models: [], thinkingLevels: [] },
];

async function render() {
  const api = {
    agentSystems: vi.fn().mockResolvedValue(systems),
    settings: vi.fn().mockResolvedValue({ builtInAgents: { system: 'Claude', model: 'sonnet', thinkingLevel: 'high' } }),
    importWorkItemFromUrl: vi.fn().mockResolvedValue({ workItemId: 'w9', runId: 'r1' }),
  };
  await TestBed.configureTestingModule({
    imports: [ImportFromUrlModalComponent],
    providers: [provideRouter([]), { provide: ApiService, useValue: api }],
  }).compileComponents();
  const router = TestBed.inject(Router);
  const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
  const fixture = TestBed.createComponent(ImportFromUrlModalComponent);
  fixture.detectChanges();
  await settle(fixture);
  const element = fixture.nativeElement as HTMLElement;
  return { fixture, element, api, navigate };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

function setValue(element: HTMLElement, selector: string, value: string) {
  const control = element.querySelector(selector) as HTMLInputElement | HTMLSelectElement;
  expect(control).toBeTruthy();
  control.value = value;
  control.dispatchEvent(new Event(control instanceof HTMLSelectElement ? 'change' : 'input'));
}

function button(element: HTMLElement, label: string): HTMLButtonElement {
  const found = Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === label);
  expect(found, `button ${label}`).toBeTruthy();
  return found as HTMLButtonElement;
}

function optionValues(element: HTMLElement, selector: string): string[] {
  return Array.from((element.querySelector(selector) as HTMLSelectElement).options).map((o) => o.value);
}

describe('ImportFromUrl', () => {
  it('walks from system and URL to agent choice and posts the import', async () => {
    const { fixture, element, api, navigate } = await render();
    expect(element.textContent).toContain('automation None');

    setValue(element, 'select[name="system"]', 'Jira');
    setValue(element, 'input[name="url"]', 'https://example.atlassian.net/browse/ABC-1');
    fixture.detectChanges();
    button(element, 'Next').click();
    await settle(fixture);

    expect(optionValues(element, 'select[name="agentSystem"]')).toEqual(['s1', 's2']);
    expect((element.querySelector('select[name="agentSystem"]') as HTMLSelectElement).value).toBe('s1');
    expect(optionValues(element, 'select[name="model"]')).toEqual(['m1', 'm2']);
    expect((element.querySelector('select[name="model"]') as HTMLSelectElement).value).toBe('m2');
    expect((element.querySelector('select[name="thinkingLevel"]') as HTMLSelectElement).value).toBe('t1');

    button(element, 'Import').click();
    await settle(fixture);

    expect(api.importWorkItemFromUrl).toHaveBeenCalledWith({
      system: 'Jira',
      url: 'https://example.atlassian.net/browse/ABC-1',
      agentSystemId: 's1',
      modelId: 'm2',
      thinkingLevelId: 't1',
    });
    expect(navigate).toHaveBeenCalledWith(['/work-items', 'w9']);
  });

  it('rejects a non-http URL', async () => {
    const { fixture, element, api } = await render();

    setValue(element, 'input[name="url"]', 'ftp://example.com/item/1');
    fixture.detectChanges();
    button(element, 'Next').click();
    await settle(fixture);

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('http');
    expect(element.querySelector('select[name="agentSystem"]')).toBeNull();
    expect(element.querySelector('input[name="url"]')).toBeTruthy();
    expect(api.importWorkItemFromUrl).not.toHaveBeenCalled();
  });
});
