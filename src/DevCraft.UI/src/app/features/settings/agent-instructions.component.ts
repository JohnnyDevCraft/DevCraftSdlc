import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService, errorMessage } from '../../core/api.service';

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
      <button type="button" class="btn primary" data-copy (click)="copy()" [disabled]="!text()">{{ copied() ? 'Copied' : 'Copy' }}</button>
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
  `,
})
export class AgentInstructionsComponent {
  private readonly api = inject(ApiService);
  protected readonly text = signal('');
  protected readonly error = signal<string | null>(null);
  protected readonly copied = signal(false);
  protected readonly copyError = signal<string | null>(null);

  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    try {
      this.text.set((await this.api.agentInstructions()).text);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async copy(): Promise<void> {
    this.copyError.set(null);
    try {
      await navigator.clipboard.writeText(this.text());
    } catch {
      try {
        const bridge = window.devcraft;
        if (!bridge?.writeClipboard) throw new Error('no clipboard');
        await bridge.writeClipboard(this.text());
      } catch {
        this.copyError.set('Could not copy to the clipboard. Select the text and copy it yourself.');
        return;
      }
    }
    this.copied.set(true);
    setTimeout(() => this.copied.set(false), 2000);
  }
}
