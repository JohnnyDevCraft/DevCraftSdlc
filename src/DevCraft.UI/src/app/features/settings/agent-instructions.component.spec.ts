import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AgentInstructionsComponent } from './agent-instructions.component';
import { ApiService } from '../../core/api.service';

const TEXT = 'Start by reading /home/me/.DevCraft/soul.md\nDevCraft API: http://127.0.0.1:5517';

const MCP = {
  command: '/home/me/.DevCraft/devcraft-service',
  arguments: ['mcp'],
  json: '{ "mcpServers": { "devcraft": { "command": "/home/me/.DevCraft/devcraft-service", "args": ["mcp"] } } }',
  codexToml: '[mcp_servers.devcraft]\ncommand = "/home/me/.DevCraft/devcraft-service"\nargs = ["mcp"]\n',
};

async function render(mcp: typeof MCP | undefined = undefined) {
  const api = { agentInstructions: vi.fn().mockResolvedValue({ text: TEXT, mcp }) };
  await TestBed.configureTestingModule({
    imports: [AgentInstructionsComponent],
    providers: [provideRouter([]), { provide: ApiService, useValue: api }],
  }).compileComponents();
  const fixture = TestBed.createComponent(AgentInstructionsComponent);
  fixture.detectChanges();
  await settle(fixture);
  return { fixture, element: fixture.nativeElement as HTMLElement, api };
}

async function settle(fixture: { detectChanges(): void; whenStable(): Promise<unknown> }) {
  for (let i = 0; i < 3; i++) {
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
  }
  await fixture.whenStable();
  fixture.detectChanges();
}

describe('AgentInstructions', () => {
  afterEach(() => {
    delete window.devcraft;
  });

  it('renders the text from the API with a back link to settings', async () => {
    const { element, api } = await render();
    expect(api.agentInstructions).toHaveBeenCalled();
    expect(element.querySelector('pre')?.textContent).toBe(TEXT);
    expect(element.querySelector('a[href="/settings"]')).toBeTruthy();
  });

  it('copy writes to the clipboard', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true });
    const { fixture, element } = await render();
    (element.querySelector('[data-copy]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(writeText).toHaveBeenCalledWith(TEXT);
    expect(element.querySelector('[data-copy]')?.textContent).toContain('Copied');
  });

  it('falls back to the Electron bridge when the clipboard API fails', async () => {
    Object.defineProperty(navigator, 'clipboard', { value: { writeText: vi.fn().mockRejectedValue(new Error('denied')) }, configurable: true });
    const writeClipboard = vi.fn().mockResolvedValue(undefined);
    window.devcraft = { writeClipboard } as never;
    const { fixture, element } = await render();
    (element.querySelector('[data-copy]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(writeClipboard).toHaveBeenCalledWith(TEXT);
  });

  it('shows the MCP server config and copies it', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true });
    const { fixture, element } = await render(MCP);
    expect(element.querySelector('[data-mcp-json]')?.textContent).toBe(MCP.json);
    expect(element.querySelector('[data-mcp-toml]')?.textContent).toBe(MCP.codexToml);
    (element.querySelector('[data-copy-mcp-toml]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(writeText).toHaveBeenCalledWith(MCP.codexToml);
    expect(element.querySelector('[data-copy-mcp-toml]')?.textContent).toContain('Copied');
    expect(element.querySelector('[data-copy]')?.textContent).not.toContain('Copied');
  });

  it('hides the MCP section when the service does not report one', async () => {
    const { element } = await render();
    expect(element.querySelector('[data-mcp]')).toBeNull();
  });
});
