import { TestBed } from '@angular/core/testing';
import { AiAssistModalComponent } from './ai-assist-modal.component';
import { ApiService } from '../core/api.service';

const systems = [
  {
    id: 's1', name: 'Claude', active: true,
    models: [{ id: 'm1', name: 'Opus', value: 'opus', active: true }, { id: 'm2', name: 'Sonnet', value: 'sonnet', active: true }],
    thinkingLevels: [{ id: 't1', name: 'High', value: 'high', active: true }],
  },
  {
    id: 's2', name: 'Codex', active: true,
    models: [{ id: 'm3', name: 'GPT-5', value: 'gpt-5', active: true }],
    thinkingLevels: [],
  },
];

async function render(lastAgent = { system: 'Codex', model: 'gpt-5', thinkingLevel: '' }) {
  const api = {
    agentSystems: vi.fn().mockResolvedValue(systems),
    settings: vi.fn().mockResolvedValue({ assist: { lastAgent }, builtInAgents: { system: 'Claude', model: 'sonnet', thinkingLevel: 'high' } }),
    assistLaunch: vi.fn().mockResolvedValue({ launched: true }),
  };
  await TestBed.configureTestingModule({
    imports: [AiAssistModalComponent],
    providers: [{ provide: ApiService, useValue: api }],
  }).compileComponents();
  const fixture = TestBed.createComponent(AiAssistModalComponent);
  fixture.componentRef.setInput('targetType', 'WorkItem');
  fixture.componentRef.setInput('targetId', 'w1');
  fixture.componentRef.setInput('label', '#42 Login');
  const closed = vi.fn();
  fixture.componentInstance.closed.subscribe(closed);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api, closed };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

function button(element: HTMLElement, text: string) {
  return Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === text) as HTMLButtonElement;
}

function select(element: HTMLElement, name: string) {
  return element.querySelector(`select[name="${name}"]`) as HTMLSelectElement;
}

describe('AiAssistModal', () => {
  it('step 1 preselects the last agent', async () => {
    const { element } = await render();
    expect(select(element, 'assistSystem').value).toBe('Codex');
    expect(select(element, 'assistModel').value).toBe('gpt-5');
  });

  it('falls back to the built-in agents without a last agent', async () => {
    const { element } = await render({ system: '', model: '', thinkingLevel: '' });
    expect(select(element, 'assistSystem').value).toBe('Claude');
    expect(select(element, 'assistModel').value).toBe('sonnet');
    expect(select(element, 'assistLevel').value).toBe('high');
  });

  it('launch is disabled without a question', async () => {
    const { fixture, element } = await render();
    button(element, 'Next').click();
    await settle(fixture);
    expect(button(element, 'Launch').disabled).toBe(true);
    const textarea = element.querySelector('textarea') as HTMLTextAreaElement;
    textarea.value = 'Why?';
    textarea.dispatchEvent(new Event('input'));
    await settle(fixture);
    expect(button(element, 'Launch').disabled).toBe(false);
  });

  it('back keeps the choices', async () => {
    const { fixture, element } = await render();
    const model = select(element, 'assistSystem');
    model.value = 'Claude';
    model.dispatchEvent(new Event('change'));
    await settle(fixture);
    button(element, 'Next').click();
    await settle(fixture);
    button(element, 'Back').click();
    await settle(fixture);
    expect(select(element, 'assistSystem').value).toBe('Claude');
    expect(select(element, 'assistModel').value).toBe('opus');
  });

  it('posts the launch payload and closes', async () => {
    const { fixture, element, api, closed } = await render();
    button(element, 'Next').click();
    await settle(fixture);
    const textarea = element.querySelector('textarea') as HTMLTextAreaElement;
    textarea.value = 'Why is "login" slow?';
    textarea.dispatchEvent(new Event('input'));
    await settle(fixture);
    button(element, 'Launch').click();
    await settle(fixture);
    expect(api.assistLaunch).toHaveBeenCalledWith({
      targetType: 'WorkItem', targetId: 'w1', agentSystem: 'Codex', model: 'gpt-5', thinkingLevel: '', question: 'Why is "login" slow?',
    });
    expect(closed).toHaveBeenCalled();
  });

  it('shows a launch error inline', async () => {
    const { fixture, element, api, closed } = await render();
    api.assistLaunch.mockRejectedValue(new Error('No terminal was found'));
    button(element, 'Next').click();
    await settle(fixture);
    const textarea = element.querySelector('textarea') as HTMLTextAreaElement;
    textarea.value = 'hi';
    textarea.dispatchEvent(new Event('input'));
    await settle(fixture);
    button(element, 'Launch').click();
    await settle(fixture);
    expect(element.querySelector('[role="alert"]')?.textContent).toContain('No terminal was found');
    expect(closed).not.toHaveBeenCalled();
  });
});
