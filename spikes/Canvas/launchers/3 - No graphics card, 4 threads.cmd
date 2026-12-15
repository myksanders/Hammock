@echo off
rem Harshest run: no graphics card at all, and only 4 processor threads.
start "" "%~dp0HammockCanvasBenchmark.exe" --render software --cores 4 --label "software, 4 threads"
