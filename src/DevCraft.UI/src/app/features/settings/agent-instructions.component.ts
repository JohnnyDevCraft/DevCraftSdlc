import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService, errorMessage } from '../../core/api.service';
import { AgentInstructions } from '../../core/models';

/** Desktop Agent Instructions (R2): the shared preamble, filled in with this machine's values, ready to copy. */
@Component({
  selector: 'dc-agent-instructions',
  imports: [RouterLink],
  template: `
    <header class="page-head sticky-head">
      <div>
        <p class="label"><a routerLink="/settings">← Settings</a></p>
        <h1>Desktop Agent Instructions</h1>
      </div>
      <span class="spacer"></span>
      <button type="button" class="btn primary" data-copy (click)="copy(text(), 'text')" [disabled]="!text()">{{ copied() === 'text' ? 'Copied' : 'Copy' }}</button>
    </header>
    <section class="panel pad">
      <p class="muted small">
        Paste this into your desktop AI app's custom instructions (Claude Desktop, ChatGPT and similar). It names the token file,
        never the token, and points the agent to <span class="mono">DevCraft-API.md</span> for the full API.
      </p>
      @if (error()) {
        <p class="error-text" role="alert">{{ error() }}</p>
      }
      @if (copyError()) {
        <p class="error-text" role="alert">{{ copyError() }}</p>
      }
      <pre class="log-output instructions">{{ text() }}</pre>
    </section>
    @if (mcp(); as m) {
      <section class="panel pad" data-mcp>
        <h2 class="label">Connect the DevCraft MCP server</h2>
        <p class="muted small">
          Add this MCP server to your desktop AI app so the agent calls DevCraft through its tools instead of curl. It reads the
          token file itself. DevCraft already gives it to the Claude Code and Codex agents it launches.
        </p>
        <h3 class="label">Claude Desktop, ChatGPT, Cursor (mcpServers JSON)</h3>
        <pre class="log-output instructions" data-mcp-json>{{ m.json }}</pre>
        <p class="actions">
          <button type="button" class="btn ghost small" data-copy-mcp-json (click)="copy(m.json, 'json')">{{ copied() === 'json' ? 'Copied' : 'Copy JSON' }}</button>
        </p>
        <h3 class="label">Codex (~/.codex/config.toml)</h3>
        <pre class="log-output instructions" data-mcp-toml>{{ m.codexToml }}</pre>
        <p class="actions">
          <button type="button" class="btn ghost small" data-copy-mcp-toml (click)="copy(m.codexToml, 'toml')">{{ copied() === 'toml' ? 'Copied' : 'Copy TOML' }}</button>
        </p>
      </section>
    }
  `,
})
export class AgentInstructionsComponent {
  private readonly api = inject(ApiService);
  protected readonly text = signal('');
  protected readonly error = signal<string | null>(null);
  protected readonly mcp = signal<AgentInstructions['mcp'] | null>(null);
  /** which block was copied last, for two seconds */
  protected readonly copied = signal<'text' | 'json' | 'toml' | null>(null);
  protected readonly copyError = signal<string | null>(null);

  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    try {
      const instructions = await this.api.agentInstructions();
      this.text.set(instructions.text);
      this.mcp.set(instructions.mcp ?? null);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async copy(value: string, which: 'text' | 'json' | 'toml'): Promise<void> {
    this.copyError.set(null);
    try {
      await navigator.clipboard.writeText(value);
    } catch {
      try {
        const bridge = window.devcraft;
        if (!bridge?.writeClipboard) throw new Error('no clipboard');
        await bridge.writeClipboard(value);
      } catch {
        this.copyError.set('Could not copy to the clipboard. Select the text and copy it yourself.');
        return;
      }
    }
    this.copied.set(which);
    setTimeout(() => this.copied.set(null), 2000);
  }
}
