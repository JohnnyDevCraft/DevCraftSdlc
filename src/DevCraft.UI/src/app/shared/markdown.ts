import { Component, computed, inject, input } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';
import DOMPurify from 'dompurify';
import { Marked, Tokens } from 'marked';
import { ConnectionService } from '../core/connection.service';
import { Connection } from '../core/models';

/**
 * Rewrites a Feature image path (`images/<featureId>/<file>`) to the service's static files route. `<img>` cannot
 * send headers, so the token goes in the query string.
 */
export function resolveImageUrl(href: string, connection: Connection | null): string {
  if (!connection || !/^\/?images\//i.test(href)) {
    return href;
  }
  const relative = href.replace(/^\/?images\//i, '');
  return `${connection.baseUrl}/files/images/${relative}?access_token=${encodeURIComponent(connection.token)}`;
}

/** Renders markdown to sanitized HTML. */
export function renderMarkdown(text: string | null | undefined, connection: Connection | null): string {
  if (!text) {
    return '';
  }
  const marked = new Marked({
    gfm: true,
    breaks: true,
    walkTokens: (token) => {
      if (token.type === 'image') {
        const image = token as Tokens.Image;
        image.href = resolveImageUrl(image.href, connection);
      }
    },
  });
  const html = marked.parse(text, { async: false }) as string;
  return DOMPurify.sanitize(html, { ADD_ATTR: ['target'] });
}

@Component({
  selector: 'dc-markdown',
  template: `<div class="markdown" [innerHTML]="html()"></div>`,
})
export class MarkdownComponent {
  private readonly sanitizer = inject(DomSanitizer);
  private readonly connection = inject(ConnectionService);

  readonly text = input<string | null | undefined>('');

  constructor() {
    // Make sure the connection (for image URLs) is resolved at least once.
    void this.connection.get().catch(() => undefined);
  }

  protected readonly html = computed<SafeHtml>(() => {
    // DOMPurify already sanitized it; bypass so Angular keeps the image query string and attributes.
    return this.sanitizer.bypassSecurityTrustHtml(renderMarkdown(this.text(), this.connection.current()));
  });
}
