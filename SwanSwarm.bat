@echo off
title Swan Swarm Visualizer
echo Starting Swan Swarm Visualizer...

start "Dashboard" /D "D:\ClaudeT\Ideas\AgentVI\Dashboard" cmd /c "dotnet run"

echo Waiting for dashboard to start...
timeout /t 6 /nobreak >nul

start "Swarm Agents" /D "D:\ClaudeT\Ideas\AgentVI\agents" cmd /c "python launch_swarm.py"

exit
