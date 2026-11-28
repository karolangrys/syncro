import * as React from "react";
import { Card, CardContent } from './ui/card';

export interface EndScreenLayoutProps {
  title: string;
  subtitle?: string;
  children?: React.ReactNode;
  footer?: React.ReactNode;
}

export function EndScreenLayout({ title, subtitle, children, footer }: EndScreenLayoutProps) {
  return (
    <Card className="max-w-2xl mx-auto">
      <CardContent className="flex flex-col items-center gap-6 p-8">
        <div className="text-center">
          <h1 className="text-4xl font-bold">{title}</h1>
          {subtitle && <p className="text-lg text-muted-foreground mt-2">{subtitle}</p>}
        </div>
        {children && <div className="w-full">{children}</div>}
        {footer && <div className="w-full mt-4">{footer}</div>}
      </CardContent>
    </Card>
  );
}
