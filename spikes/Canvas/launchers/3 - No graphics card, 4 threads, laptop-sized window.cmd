@echo off
rem Harshest laptop-like run: no graphics card at all, only 4 processor threads, a 1920x1080 window.
start "" "%~dp0HammockCanvasBenchmark.exe" --render software --cores 4 --window 1920x1080 --label "software, 4 threads, laptop-sized"
